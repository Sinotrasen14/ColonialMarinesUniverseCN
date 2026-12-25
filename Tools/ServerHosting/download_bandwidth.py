"""Live bandwidth limits for proxied SS14 resource downloads."""
import collections
import ctypes
import contextlib
import http.client
import json
import logging
import math
import os
import socket
import struct
import threading
import time
from dataclasses import asdict, dataclass
from pathlib import Path
from urllib.parse import urlsplit


HERE = Path(__file__).resolve().parent
SETTINGS_PATH = HERE / "download_bandwidth.json"
STATUS_PATH = HERE / "download_bandwidth_status.json"
LOG = logging.getLogger("download_bandwidth")
CHUNK = 16 * 1024
RESERVATION_SECONDS = 5
MBPS = 125_000  # Mbps (decimal megabits per second) to bytes per second.


@dataclass(frozen=True)
class BandwidthSettings:
    mode: str = "fixed"
    fixed_rate_kib: int = 512
    max_connections: int = 4
    total_mbps: float = 25
    reserve_mbps: float = 3
    interface_index: int = 0

    def __post_init__(self):
        if self.mode not in ("fixed", "dynamic"):
            raise ValueError("Invalid bandwidth mode")
        if self.fixed_rate_kib < 0 or self.max_connections < 1 or self.interface_index < 0:
            raise ValueError("Invalid fixed rate, connection count or interface index")
        if (not math.isfinite(self.total_mbps) or not math.isfinite(self.reserve_mbps)
                or not 0 <= self.reserve_mbps < self.total_mbps):
            raise ValueError("Reserve must be nonnegative and less than total bandwidth")

    @classmethod
    def load(cls, path: Path, defaults=None):
        if not path.exists():
            return defaults or cls()
        return cls(**json.loads(path.read_text(encoding="utf-8")))

    def save(self, path: Path):
        write_json(path, asdict(self))


def write_json(path: Path, data):
    temp = path.with_suffix(".tmp")
    temp.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
    temp.replace(path)


class WindowsInterfaceRow(ctypes.Structure):
    """Windows IP Helper MIB_IFROW, which exposes the interface's transmitted byte count."""
    _fields_ = [
        ("name", ctypes.c_wchar * 256),
        ("index", ctypes.c_uint32),
        ("type", ctypes.c_uint32),
        ("mtu", ctypes.c_uint32),
        ("speed", ctypes.c_uint32),
        ("physical_length", ctypes.c_uint32),
        ("physical_address", ctypes.c_ubyte * 8),
        *[(name, ctypes.c_uint32) for name in (
            "admin_status", "oper_status", "last_change", "in_octets", "in_unicast", "in_nonunicast",
            "in_discards", "in_errors", "in_unknown_protocols", "out_octets", "out_unicast",
            "out_nonunicast", "out_discards", "out_errors", "out_queue", "description_length")],
        ("description", ctypes.c_ubyte * 256),
    ]


def read_interface(index: int) -> tuple[int, int]:
    """Return the selected interface index and its unsigned 32-bit transmitted-byte counter."""
    if os.name != "nt":
        raise OSError("Automatic bandwidth measurement requires Windows")
    ip = ctypes.windll.iphlpapi
    if index == 0:
        selected = ctypes.c_uint32()
        destination = struct.unpack("=I", socket.inet_aton("1.1.1.1"))[0]
        result = ip.GetBestInterface(destination, ctypes.byref(selected))
        if result:
            raise OSError(f"GetBestInterface: {result}")
        index = selected.value
    row = WindowsInterfaceRow()
    row.index = index
    result = ip.GetIfEntry(ctypes.byref(row))
    if result:
        raise OSError(f"GetIfEntry({index}): {result}")
    return index, row.out_octets


def remaining_budget(settings: BandwidthSettings, other_bytes_per_second: float) -> float:
    return max(0.0, (settings.total_mbps - settings.reserve_mbps) * MBPS - other_bytes_per_second)


class BandwidthController:
    """Counts admitted streams, estimates other outbound traffic and shares a live bandwidth budget."""

    def __init__(self, path=SETTINGS_PATH, status_path=STATUS_PATH, defaults=None, sampler=read_interface):
        self.path = path
        self.status_path = status_path
        self.defaults = defaults or BandwidthSettings()
        self.settings = BandwidthSettings.load(path, self.defaults)
        self.sampler = sampler
        self.condition = threading.Condition()
        self.active = 0
        self.downloads = 0
        self.reservations = collections.deque()
        self.sent = 0
        self.budget = 0.0
        self.tokens = 0.0
        self.token_time = time.monotonic()
        self.previous_sample = None
        self.other_rate = None
        self.interface = None
        self.total_rate = None
        self.download_rate = 0.0
        self.error = ""
        self.last_settings_error = ""
        self.stop_event = threading.Event()

    def start(self):
        threading.Thread(target=self._monitor, name="download-bandwidth", daemon=True).start()

    def stop(self):
        self.stop_event.set()
        with self.condition:
            self.condition.notify_all()

    def _refill(self, now):
        capacity = max(1.0, self.budget * 0.1) if self.budget > 0 else 0.0
        self.tokens = min(capacity, self.tokens + max(0, now - self.token_time) * self.budget)
        self.token_time = now

    def _monitor(self):
        while not self.stop_event.is_set():
            self.sample()
            self.stop_event.wait(1)

    def sample(self):
        """Refresh configuration and sample the selected interface; never hold the stream lock during I/O."""
        try:
            settings = BandwidthSettings.load(self.path, self.defaults)
            self.last_settings_error = ""
        except (OSError, ValueError, TypeError) as error:
            if str(error) != self.last_settings_error:
                LOG.warning("Keeping previous bandwidth settings: %s", error)
                self.last_settings_error = str(error)
            settings = self.settings
        try:
            index, counter = self.sampler(settings.interface_index)
            error = ""
        except OSError as exc:
            index, counter = None, None
            error = str(exc)

        now = time.monotonic()
        with self.condition:
            previous = self.previous_sample
            old = self.settings
            self._refill(now)
            self.settings = settings
            if old != settings:
                LOG.info("Bandwidth settings: mode=%s fixed=%s KiB/s max=%s total=%s Mbps reserve=%s Mbps interface=%s",
                         settings.mode, settings.fixed_rate_kib, settings.max_connections, settings.total_mbps,
                         settings.reserve_mbps, settings.interface_index)
            if error and error != self.error:
                LOG.warning("Bandwidth measurement unavailable: %s", error)
            self.error = error
            self.interface = index
            self.total_rate = None
            self.download_rate = 0.0
            if previous is not None:
                old_time, old_index, old_counter, old_sent = previous
                elapsed = max(now - old_time, 0.001)
                self.download_rate = (self.sent - old_sent) / elapsed
                if index is not None and index == old_index:
                    self.total_rate = ((counter - old_counter) & 0xffffffff) / elapsed
            self.previous_sample = (now, index, counter, self.sent)
            if self.total_rate is None:
                # No usable estimate yet. Dynamic transfers wait for a valid sample.
                self.other_rate = None
                self.budget = 0.0
            else:
                measured_other = max(0.0, self.total_rate - self.download_rate)
                # Respond to a rise immediately and release unused bandwidth gradually.
                self.other_rate = measured_other if self.other_rate is None else max(
                    measured_other, self.other_rate * 0.75 + measured_other * 0.25)
                self.budget = remaining_budget(settings, self.other_rate)
            if old.mode != settings.mode or old.interface_index != settings.interface_index:
                self.tokens = 0.0
            else:
                self.tokens = min(self.tokens, self.budget * 0.1)
            self.condition.notify_all()
            status = {"timestamp": time.time(), "mode": settings.mode, "active": self.active,
                      "max_connections": settings.max_connections, "interface_index": self.interface,
                      "total_mbps": self.total_rate / MBPS if self.total_rate is not None else None,
                      "other_mbps": self.other_rate / MBPS if self.other_rate is not None else None,
                      "download_mbps": self.download_rate / MBPS,
                      "budget_mbps": self.budget / MBPS if settings.mode == "dynamic"
                      else settings.fixed_rate_kib * 1024 * self.active / MBPS,
                      "fixed_unlimited": settings.mode == "fixed" and settings.fixed_rate_kib == 0,
                      "error": self.error or self.last_settings_error}
        try:
            write_json(self.status_path, status)
        except OSError:
            LOG.debug("Could not update bandwidth status", exc_info=True)

    def reserve_origin(self, limit: int) -> bool:
        """Claim a game server download slot for a request nginx is about to send back to relay_download."""
        with self.condition:
            now = time.monotonic()
            while self.reservations and self.reservations[0] <= now:
                self.reservations.popleft()
            pending = len(self.reservations)
            # Past max_connections the relay would refuse the download, so that limit applies here as well.
            if (self.downloads + pending >= limit
                    or self.active + pending >= self.settings.max_connections):
                return False
            self.reservations.append(now + RESERVATION_SECONDS)
            return True

    def admit(self, resource=False):
        with self.condition:
            if resource and self.reservations:
                self.reservations.popleft()
            if self.active >= self.settings.max_connections:
                return None
            self.active += 1
            self.downloads += resource
            self.condition.notify_all()
            return DownloadStream(self, resource)

    def current_download(self, count):
        with self.condition:
            self.sent += count


class DownloadStream:
    def __init__(self, controller, resource=False):
        self.controller = controller
        self.resource = resource
        self.tokens = 0.0
        self.time = time.monotonic()
        self.mode = None

    def __enter__(self):
        return self

    def __exit__(self, *_):
        with self.controller.condition:
            self.controller.active -= 1
            self.controller.downloads -= self.resource
            self.controller.condition.notify_all()

    def permit(self, maximum):
        """Return an allowed byte count, using a per-stream bucket and a shared dynamic bucket."""
        controller = self.controller
        deadline = time.monotonic() + 120
        with controller.condition:
            while not controller.stop_event.is_set():
                now = time.monotonic()
                settings = controller.settings
                dynamic = settings.mode == "dynamic"
                rate = controller.budget / controller.active if dynamic else settings.fixed_rate_kib * 1024
                if not dynamic and rate == 0:
                    return maximum
                if self.mode != settings.mode:
                    self.mode = settings.mode
                    self.tokens = 0.0
                    self.time = now
                capacity = max(1.0, rate * 0.1) if rate > 0 else 0.0
                self.tokens = min(capacity, self.tokens + max(0, now - self.time) * rate)
                self.time = now
                controller._refill(now)
                available = min(self.tokens, controller.tokens) if dynamic else self.tokens
                # Small chunks keep the rate responsive while avoiding a write syscall for every byte.
                count = min(maximum, int(available))
                if count >= min(maximum, 1024) or (rate > 0 and count >= min(maximum, max(1, int(rate * 0.1)))):
                    self.tokens -= count
                    if dynamic:
                        controller.tokens -= count
                    return count
                if now >= deadline:
                    raise TimeoutError("Download paused for 120 seconds")
                controller.condition.wait(0.05)
        raise OSError("Download controller is stopping")


HOP_HEADERS = {"connection", "keep-alive", "proxy-authenticate", "proxy-authorization", "te",
               "trailer", "transfer-encoding", "upgrade", "host", "content-length"}


def relay_download(handler, upstream, controller):
    """Stream an origin response through the controller, preserving the ACZ HTTP protocol."""
    paced = handler.command not in ("OPTIONS", "HEAD")
    # Manifest requests are paced too, but only resource downloads count towards max_origin_downloads.
    resource = handler.command == "POST" and urlsplit(handler.path).path == "/download"
    stream = controller.admit(resource) if paced else None
    if paced and stream is None:
        handler._answer(429, b"Too many resource downloads; please retry", reason="Too many resource downloads")
        return
    with stream if paced else contextlib.nullcontext():
        connection = None
        headers_sent = False
        try:
            length = int(handler.headers.get("Content-Length") or 0)
            if length < 0 or length > 16 * 1024 * 1024:
                return handler._answer(400, b"Invalid download request length")
            body = handler.rfile.read(length) if length else None
            if length and len(body) != length:
                return handler._answer(400, b"Incomplete download request")
            target = urlsplit(upstream)
            connection = http.client.HTTPConnection(target.hostname, target.port, timeout=60)
            headers = {key: value for key, value in handler.headers.items()
                       if key.lower() not in HOP_HEADERS and key.lower() != "x-cmu-origin"}
            connection.request(handler.command, handler.path, body=body, headers=headers)
            response = connection.getresponse()
            has_body = handler.command != "HEAD" and response.status not in (204, 304) and response.status >= 200
            chunked = has_body and response.getheader("Content-Length") is None
            handler.protocol_version = "HTTP/1.1"
            handler.close_connection = True
            handler.send_response(response.status, response.reason)
            for key, value in response.getheaders():
                if key.lower() not in HOP_HEADERS or key.lower() == "content-length":
                    handler.send_header(key, value)
            if chunked:
                handler.send_header("Transfer-Encoding", "chunked")
            handler.send_header("Connection", "close")
            handler.end_headers()
            headers_sent = True
            if not has_body:
                return
            while data := response.read1(CHUNK):
                offset = 0
                while offset < len(data):
                    size = stream.permit(len(data) - offset) if stream else len(data) - offset
                    payload = data[offset:offset + size]
                    if chunked:
                        handler.wfile.write(f"{size:x}\r\n".encode("ascii") + payload + b"\r\n")
                    else:
                        handler.wfile.write(payload)
                    if stream:
                        controller.current_download(size)
                    offset += size
            if chunked:
                handler.wfile.write(b"0\r\n\r\n")
        except (OSError, http.client.HTTPException, ValueError) as error:
            LOG.info("Origin download ended: %s", error)
            handler.close_connection = True
            if not headers_sent:
                handler._answer(502, b"Resource server unavailable")
        finally:
            if connection is not None:
                connection.close()
