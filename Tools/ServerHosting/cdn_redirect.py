#!/usr/bin/env python3
"""
Routes large ACZ updates to a full CDN ZIP on the player's next connection.

nginx forwards /info and /download with X-Real-IP and X-CDN-Mainland.
Small updates return 418 so nginx forwards the original request to the game server, unless max_origin_downloads
players are already downloading from it: then they are treated as large.
Large updates return 409 and remember the address and manifest; the next /info advertises the CDN ZIP.

Settings live in cdn_redirect.ini next to this file (see cdn_redirect.example.ini) and are re-read whenever the
file changes. Secret keys never go in it: a target names an AWS CLI profile (the shared credentials file that
setup_cdn_redirect.py writes and the upload commands use) or the environment variables holding them.

    python cdn_redirect.py [--config cdn_redirect.ini]
"""
import argparse
import collections
import configparser
import datetime
import hashlib
import hmac
import logging
import os
import itertools
import json
import re
import struct
import threading
import time
import urllib.parse
import urllib.request
from dataclasses import dataclass
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from download_bandwidth import BandwidthController, BandwidthSettings, SETTINGS_PATH, relay_download

HERE = Path(__file__).resolve().parent
log = logging.getLogger("cdn_redirect")
MIB = 1024 * 1024
CLEAR_ROUTES_PATH = "/admin/clear-routes"
MAX_REQUEST_BODY = 16 * MIB
DEFAULT_THRESHOLD_MIB = 150
DEFAULT_RECONNECT_MINUTES = 10


def target_signature(ini: configparser.ConfigParser) -> str:
    """Identify storage locations separately from hot-reloadable limits and link lifetimes."""
    keys = ("type", "endpoint", "account", "region", "bucket", "prefix", "addressing", "base_url", "profile",
            "access_key_env", "secret_key_env")
    sections = ["target.cn", "target.default", "upload.cn"]
    if ini.get("upload", "overseas", fallback="r2") == "r2":
        sections.append("upload.r2")
    values = {section: {key: ini.get(section, key, fallback="") for key in keys}
              for section in sections if ini.has_section(section)}
    values["upload"] = {"overseas": ini.get("upload", "overseas", fallback="")}
    return hashlib.sha256(json.dumps(values, sort_keys=True).encode()).hexdigest()


def presign_s3_get(endpoint: str, region: str, bucket: str, key: str, access_key: str, secret_key: str,
                   expires: int, extra_params: dict[str, str], virtual_host: bool = True,
                   now: datetime.datetime | None = None) -> str:
    """An AWS Signature V4 query-string signed GET URL, as S3-compatible stores accept."""
    parsed = urllib.parse.urlsplit(endpoint)
    host = f"{bucket}.{parsed.netloc}" if virtual_host else parsed.netloc
    path = "/" + urllib.parse.quote(key, safe="/~")
    if not virtual_host:
        path = "/" + urllib.parse.quote(bucket, safe="~") + path

    now = now or datetime.datetime.now(datetime.timezone.utc)
    amz_date = now.strftime("%Y%m%dT%H%M%SZ")
    scope = f"{now.strftime('%Y%m%d')}/{region}/s3/aws4_request"
    params = {
        "X-Amz-Algorithm": "AWS4-HMAC-SHA256",
        "X-Amz-Credential": f"{access_key}/{scope}",
        "X-Amz-Date": amz_date,
        "X-Amz-Expires": str(expires),
        "X-Amz-SignedHeaders": "host",
        **extra_params,
    }
    query = "&".join(f"{urllib.parse.quote(k, safe='~')}={urllib.parse.quote(v, safe='~')}"
                     for k, v in sorted(params.items()))
    canonical = f"GET\n{path}\n{query}\nhost:{host}\n\nhost\nUNSIGNED-PAYLOAD"
    to_sign = "\n".join(["AWS4-HMAC-SHA256", amz_date, scope, hashlib.sha256(canonical.encode()).hexdigest()])

    signing_key = ("AWS4" + secret_key).encode()
    for part in (now.strftime("%Y%m%d"), region, "s3", "aws4_request"):
        signing_key = hmac.new(signing_key, part.encode(), hashlib.sha256).digest()
    signature = hmac.new(signing_key, to_sign.encode(), hashlib.sha256).hexdigest()
    return f"{parsed.scheme}://{host}{path}?{query}&X-Amz-Signature={signature}"


class Config:
    """cdn_redirect.ini, re-read when it changes."""

    def __init__(self, path: Path):
        self.path = path
        self._mtime = None
        self._parser = configparser.ConfigParser(inline_comment_prefixes=(";", "#"), interpolation=None)
        self._lock = threading.Lock()

    def get(self) -> configparser.ConfigParser:
        with self._lock:
            mtime = self.path.stat().st_mtime_ns
            if mtime != self._mtime:
                parser = configparser.ConfigParser(inline_comment_prefixes=(";", "#"), interpolation=None)
                with open(self.path, encoding="utf-8") as f:
                    parser.read_file(f)
                self._parser, self._mtime = parser, mtime
                policy = DownloadPolicy.load(parser["redirect"])
                log.info("Loaded %s; route=%s domestic=%s overseas=%s",
                         self.path, policy.mode, policy.cn, policy.default)
            return self._parser


class Quota:
    """How many links each address has had within the window."""

    def __init__(self):
        self._handed = collections.defaultdict(collections.deque)
        self._lock = threading.Lock()

    def take(self, address: str, limit: int, window: float) -> bool:
        now = time.monotonic()
        with self._lock:
            times = self._handed[address]
            while times and now - times[0] > window:
                times.popleft()
            if limit > 0 and len(times) >= limit:
                return False
            times.append(now)
            return True


@dataclass(frozen=True)
class TargetZip:
    name: str
    sha256: str
    size: int


def manual_object_name(value: str, manifest_hash: str, sha256: str) -> str:
    if not value and not sha256:
        raise ValueError("Manual ZIP filename is required when its SHA256 is omitted")
    name = value or f"{manifest_hash.upper()}-{sha256.upper()}.zip"
    if not re.fullmatch(r"[A-Za-z0-9._-]+\.zip", name, flags=re.IGNORECASE):
        raise ValueError("Manual ZIP object name must be a .zip filename without a folder")
    return name


def configured_manual_zip(ini: configparser.ConfigParser, target: str, manifest_hash: str) -> TargetZip | None:
    section = "upload.cn" if target == "cn" else "upload.r2"
    if ini.getboolean(section, "auto_upload", fallback=True):
        return None
    fields = [ini.get(section, key, fallback="").strip() for key in
              ("manual_manifest_hash", "manual_zip_hash", "manual_zip_size")]
    name = ini.get(section, "manual_zip_name", fallback="").strip()
    if not any(fields) and not name:
        return None
    manifest, sha256, size = fields
    if ((manifest and not re.fullmatch(r"[0-9a-fA-F]{64}", manifest))
            or (sha256 and not re.fullmatch(r"[0-9a-fA-F]{64}", sha256))):
        raise ValueError("Invalid manual ZIP manifest hash or SHA256")
    if manifest and manifest.upper() != manifest_hash.upper():
        raise ValueError("Manual ZIP was verified against a different server manifest")
    size = int(size)
    if size <= 0:
        raise ValueError("Manual ZIP size must be positive")
    return TargetZip(manual_object_name(name, manifest_hash, sha256), sha256.upper(), size)


@dataclass(frozen=True)
class Build:
    manifest_hash: str
    zip_hash: str
    zip_name: str
    sizes: tuple[int, ...]
    blob_indices: tuple[int, ...]
    target_signature: str = ""
    ready_targets: tuple[str, ...] = ("cn", "default")
    target_zips: dict[str, TargetZip] | None = None

    def verified_zip(self, ini: configparser.ConfigParser, target: str) -> TargetZip | None:
        if target not in self.ready_targets:
            return None
        selected = (self.target_zips.get(target) if self.target_zips is not None else
                    TargetZip(self.zip_name, self.zip_hash, 0))
        try:
            expected = configured_manual_zip(ini, target, self.manifest_hash)
        except (ValueError, configparser.Error):
            return None
        if expected is not None and expected != selected:
            return None
        return selected

    def missing(self, body: bytes) -> tuple[int, bool]:
        """Count the uncompressed bytes of each requested blob once, and identify a full download."""
        if not body or len(body) % 4:
            raise ValueError("Invalid ACZ request body")
        requested = set()
        blobs = set()
        for (index,) in struct.iter_unpack("<i", body):
            if not 0 <= index < len(self.sizes) or index in requested:
                raise ValueError("Invalid or duplicate manifest index")
            requested.add(index)
            blobs.add(self.blob_indices[index])
        return sum(self.sizes[index] for index in blobs), len(blobs) == len(set(self.blob_indices))


class BuildCatalog:
    """The atomically published, uploaded ZIP and its manifest index sizes."""

    def __init__(self, path: Path):
        self.path = path
        self._mtime = None
        self._build = None
        self._lock = threading.Lock()

    def get(self) -> Build | None:
        with self._lock:
            if not self.path.exists():
                self._mtime, self._build = None, None
                return None
            mtime = self.path.stat().st_mtime_ns
            if mtime != self._mtime:
                self._build = None
                data = json.loads(self.path.read_text(encoding="ascii"))
                if data:
                    target_zips = None
                    if "target_zips" in data:
                        target_zips = {target: TargetZip(**entry) for target, entry in data["target_zips"].items()}
                    build = Build(data["manifest_hash"], data["zip_hash"], data["zip_name"],
                                  tuple(data["sizes"]), tuple(data["blob_indices"]), data.get("target_signature", ""),
                                  tuple(data.get("ready_targets", ("cn", "default"))), target_zips)
                    if (not build.sizes or len(build.sizes) != len(build.blob_indices)
                            or any(not 0 <= i < len(build.sizes) for i in build.blob_indices)):
                        raise ValueError("Invalid CDN build index")
                    self._build = build
                self._mtime = mtime
            return self._build


class Routes:
    """Short-lived address/build records. Only an actual /download can select a CDN route."""

    def __init__(self):
        self._routes = {}
        self._lock = threading.Lock()

    def observe(self, address: str, manifest: str, window: float) -> str:
        now = time.monotonic()
        with self._lock:
            for key, (_, _, expiry) in list(self._routes.items()):
                if expiry <= now:
                    del self._routes[key]
            previous = self._routes.get(address)
            if previous is not None and previous[0] == manifest:
                return previous[1]
            self._routes[address] = (manifest, "probe", now + window)
            return "probe"

    def get(self, address: str, manifest: str) -> str | None:
        with self._lock:
            previous = self._routes.get(address)
            if previous is not None and previous[0] == manifest and previous[2] > time.monotonic():
                return previous[1]
            return None

    def set(self, address: str, manifest: str, route: str, window: float):
        with self._lock:
            self._routes[address] = (manifest, route, time.monotonic() + window)

    def forget(self, address: str):
        with self._lock:
            self._routes.pop(address, None)

    def clear(self) -> int:
        """Forget every address, returning how many unexpired records there were."""
        with self._lock:
            now = time.monotonic()
            count = sum(expiry > now for _, _, expiry in self._routes.values())
            self._routes.clear()
            return count


@dataclass(frozen=True)
class DownloadPolicy:
    mode: str
    cn: str
    default: str
    pause_message: str

    @classmethod
    def load(cls, settings):
        mode = settings.get("route_mode", "auto") if settings.getboolean("enabled", True) else "origin"
        return cls(mode, settings.get("cn_route", "enabled"), settings.get("default_route", "enabled"),
                   settings.get("pause_message", "资源下载暂时不可用，请稍后重新连接服务器。"))

    def resolve(self, mainland: bool, ini: configparser.ConfigParser) -> str:
        """Resolve the global override and the disabled-CDN fallbacks without cycling."""
        if self.mode == "origin":
            return "origin"
        target = self.mode if self.mode in ("cn", "default") else "cn" if mainland else "default"
        if target == "cn" and not ini.has_section("target.cn"):
            target = "default"
        visited = set()
        while target in ("cn", "default"):
            # Older configurations can use the domestic platform for both regions.
            if target == "default" and ini.get("upload", "overseas", fallback="r2") == "bitiful":
                target = "cn"
            if target in visited or not ini.has_section("target." + target):
                return "blocked"
            visited.add(target)
            action = self.cn if target == "cn" else self.default
            if action == "enabled":
                return target
            if action != "other":
                return action if action in ("origin", "blocked") else "blocked"
            target = "default" if target == "cn" else "cn"
        return "blocked"

    def record_key(self, manifest: str) -> str:
        # Changes also invalidate an address's previous quota fallback or reconnect decision.
        return f"{manifest}:{self.mode}:{self.cn}:{self.default}"

    def strict(self, mainland: bool, ini: configparser.ConfigParser) -> bool:
        if self.mode != "auto":
            return True
        domestic = mainland or ini.get("upload", "overseas", fallback="r2") == "bitiful"
        return (self.cn if domestic and ini.has_section("target.cn") else self.default) != "enabled"

    def enabled_targets(self, ini: configparser.ConfigParser) -> list[str]:
        return [name for name, action in (("cn", self.cn), ("default", self.default))
                if action == "enabled" and ini.has_section("target." + name)
                and (name != "default" or ini.get("upload", "overseas", fallback="r2") != "bitiful")]


_link_counter = itertools.count()
_link_counter_lock = threading.Lock()


def credentials_file() -> Path:
    return Path(os.environ.get("AWS_SHARED_CREDENTIALS_FILE") or Path.home() / ".aws" / "credentials")


def target_keys(target: configparser.SectionProxy) -> tuple[str, str]:
    """The target's key pair, from its AWS CLI profile or from the environment variables it names."""
    if profile := target.get("profile"):
        creds = configparser.ConfigParser(interpolation=None)
        creds.read(credentials_file(), encoding="utf-8")
        return creds[profile]["aws_access_key_id"], creds[profile]["aws_secret_access_key"]
    return os.environ[target["access_key_env"]], os.environ[target["secret_key_env"]]


def build_link(target: configparser.SectionProxy, name: str) -> str:
    kind = target.get("type", "static")
    if kind == "static":
        base = target["base_url"]
        return (base if base.endswith("/") else base + "/") + urllib.parse.quote(name)
    if kind == "s3":
        access_key, secret_key = target_keys(target)
        # Links signed in the same second are identical unless something differs, and with a per-link request
        # limit, two players sharing one link would leave the second with a 403. Stepping the lifetime through
        # expires .. expires + expires_jitter keeps up to expires_jitter + 1 links a second apart.
        with _link_counter_lock:
            step = next(_link_counter)
        expires = target.getint("expires", 600) + step % (target.getint("expires_jitter", 60) + 1)
        extra = {}
        if target.getint("max_requests", 0) > 0:
            extra[target.get("max_requests_param", "x-bitiful-max-requests")] = target["max_requests"]
        return presign_s3_get(target["endpoint"], target["region"], target["bucket"],
                              target.get("prefix", "") + name, access_key, secret_key, expires, extra,
                              virtual_host=target.get("addressing", "virtual") == "virtual")
    raise ValueError(f"Unknown target type {kind}")


def make_handler(config: Config, quota: Quota, catalog: BuildCatalog, routes: Routes, upstream: str,
                 bandwidth: BandwidthController | None = None, cdn_enabled: bool = True):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, format, *args):
            pass

        def _answer(self, status: int, body: bytes = b"", content_type: str = "text/plain; charset=utf-8",
                    reason: str | None = None):
            self.send_response(status, reason)
            self.send_header("Cache-Control", "no-store")
            self.send_header("Content-Type", content_type)
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            if body:
                self.wfile.write(body)

        def _address(self) -> str:
            return self.headers.get("X-Real-IP", self.client_address[0])

        def _policy_route(self, ini: configparser.ConfigParser):
            policy = DownloadPolicy.load(ini["redirect"])
            mainland = self.headers.get("X-CDN-Mainland") == "1"
            return policy, policy.resolve(mainland, ini), policy.strict(mainland, ini)

        def _paused(self, policy: DownloadPolicy, detail: str):
            log.info("%s: download paused (%s)", self._address(), detail)
            self._answer(409, policy.pause_message.encode("utf-8"),
                         reason="Resource downloads temporarily unavailable; reconnect later")

        def _engine_info(self, path: str) -> dict:
            with urllib.request.urlopen(upstream + path, timeout=30) as response:
                return json.load(response)

        def _paced_request(self):
            # Only nginx's internal origin location supplies this header.
            return bandwidth is not None and self.headers.get("X-CMU-Origin") == "1" and (
                urllib.parse.urlsplit(self.path).path in ("/download", "/manifest.txt"))

        def do_GET(self):
            if self._paced_request():
                return relay_download(self, upstream, bandwidth)
            url = urllib.parse.urlsplit(self.path)
            if url.path == "/health":
                return self._answer(200)
            if url.path != "/info":
                return self._answer(404)
            if not cdn_enabled:
                return self._answer(418)
            if urllib.parse.parse_qs(url.query).get("can_skip_build") == ["1"]:
                return self._answer(418)

            try:
                ini = config.get()
                settings = ini["redirect"]
                policy, destination, strict = self._policy_route(ini)
                if destination in ("origin", "blocked"):
                    return self._answer(418)
                build = catalog.get()
                if build is None or build.target_signature != target_signature(ini):
                    return self._answer(418)
                selected_zip = build.verified_zip(ini, destination)
                if selected_zip is None:
                    return self._answer(418)

                address = self._address()
                info = self._engine_info(self.path)
                engine_build = info.get("build")
                if not engine_build or engine_build.get("manifest_hash") != build.manifest_hash:
                    routes.forget(address)
                    return self._answer(418)

                window = settings.getfloat("reconnect_window_minutes", DEFAULT_RECONNECT_MINUTES) * 60
                record = policy.record_key(build.manifest_hash)
                route = routes.observe(address, record, window)
                if route == "cdn":
                    if not quota.take(address, settings.getint("quota_per_ip", 3),
                                      settings.getfloat("quota_window_minutes", 60) * 60):
                        # Preserve the configured origin fallback without repeatedly rejecting the download.
                        fallback = "blocked" if strict else "origin"
                        routes.set(address, record, fallback, window)
                        log.info("%s is over its CDN quota; fallback=%s", address, fallback)
                    else:
                        try:
                            target = ini["target." + destination]
                            link = build_link(target, selected_zip.name)
                        except Exception:
                            fallback = "blocked" if strict else "origin"
                            routes.set(address, record, fallback, window)
                            log.exception("Could not issue a CDN link for %s; fallback=%s", address, fallback)
                        else:
                            engine_build.update(acz=False, download_url=link,
                                                manifest_url=None, manifest_download_url=None)
                            # The archives can have different ZIP encodings for the same resource manifest.
                            # Leave the optional archive hash absent; keep the content manifest identity.
                            engine_build.pop("hash", None)
                            log.info("%s -> %s (ZIP on reconnect)", address, target.name)
                self._answer(200, json.dumps(info, ensure_ascii=False).encode("utf-8"), "application/json; charset=utf-8")
            except Exception:
                log.exception("Could not handle /info; forwarding to the game server")
                self._answer(418)

        def do_HEAD(self):
            if self._paced_request():
                return relay_download(self, upstream, bandwidth)
            self._answer(418)

        def do_OPTIONS(self):
            if self._paced_request():
                return relay_download(self, upstream, bandwidth)
            self._answer(418)

        def _clear_routes(self):
            # nginx never forwards this path here. The header keeps web pages open on this machine from calling it.
            if self.headers.get("X-CMU-Admin") != "1":
                return self._answer(403)
            count = routes.clear()
            log.info("Cleared %d address route records", count)
            self._answer(200, json.dumps({"cleared": count}).encode("ascii"), "application/json")

        def do_POST(self):
            if self.path == CLEAR_ROUTES_PATH:
                return self._clear_routes()
            if urllib.parse.urlsplit(self.path).path != "/download":
                return self._answer(404)
            if self._paced_request():
                return relay_download(self, upstream, bandwidth)
            if not cdn_enabled:
                # nginx sends the original request to the bandwidth-controlled origin location.
                return self._answer(418)
            policy = None
            strict = False
            try:
                length = int(self.headers.get("Content-Length") or 0)
                if not 0 < length <= MAX_REQUEST_BODY:
                    return self._answer(418)
                body = self.rfile.read(length)
                if len(body) != length or self.headers.get("X-Robust-Download-Protocol") != "1":
                    return self._answer(418)

                ini = config.get()
                settings = ini["redirect"]
                policy, destination, strict = self._policy_route(ini)
                if destination == "origin":
                    log.info("%s -> game server (configured route)", self._address())
                    return self._answer(418)
                build = catalog.get()
                if build is None or build.target_signature != target_signature(ini):
                    if destination == "blocked" or strict:
                        return self._paused(policy, "CDN unavailable or publication pending")
                    log.info("%s -> game server (CDN publication pending)", self._address())
                    return self._answer(418)

                address = self._address()
                window = settings.getfloat("reconnect_window_minutes", DEFAULT_RECONNECT_MINUTES) * 60
                record = policy.record_key(build.manifest_hash)
                route = routes.get(address, record)
                if route is None:
                    # Normally /info already established the build. Check a standalone or resumed POST too.
                    engine_build = self._engine_info("/info?can_skip_build=1").get("build")
                    if not engine_build or engine_build.get("manifest_hash") != build.manifest_hash:
                        if strict:
                            return self._paused(policy, "CDN build differs from current game server")
                        return self._answer(418)
                    route = routes.observe(address, record, window)
                if route == "origin":
                    return self._answer(418)
                if route == "blocked":
                    return self._paused(policy, "CDN link unavailable")

                missing, full = build.missing(body)
                threshold = settings.getfloat("download_threshold_mib", DEFAULT_THRESHOLD_MIB) * MIB
                small = policy.mode == "auto" and not full and missing <= threshold
                overflow = False
                if small:
                    limit = settings.getint("max_origin_downloads", 0)
                    # Without a usable CDN, a small update still belongs on the game server however busy it is.
                    overflow = (limit > 0 and bandwidth is not None and destination != "blocked"
                                and build.verified_zip(ini, destination) is not None
                                and not bandwidth.reserve_origin(limit))
                    if not overflow:
                        log.info("%s: %.1f MiB missing; incremental download", address, missing / MIB)
                        return self._answer(418)

                if destination == "blocked":
                    return self._paused(policy, "CDN disabled by administrator")
                if build.verified_zip(ini, destination) is None:
                    if strict:
                        return self._paused(policy, "selected CDN has not been published")
                    log.info("%s -> game server (selected CDN has not been published)", address)
                    return self._answer(418)
                routes.set(address, record, "cdn", window)
                log.info("%s: %.1f MiB missing%s; reconnect required -> target.%s", address, missing / MIB,
                         " (full download)" if full else " (game server downloads full)" if overflow else "",
                         destination)
                self._answer(409, "请重新连接服务器，你会被分配到更快的下载线路。".encode("utf-8"),
                             reason="Reconnect to use a faster download route")
            except ValueError:
                # Let the engine validate malformed requests according to its own protocol.
                self._answer(418)
            except Exception:
                if policy is not None and strict:
                    log.exception("Could not classify a download on the configured CDN route")
                    return self._paused(policy, "CDN route unavailable")
                log.exception("Could not classify download; forwarding to the game server")
                self._answer(418)

    return Handler


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--config", default=str(HERE / "cdn_redirect.ini"))
    parser.add_argument("--build", default=str(HERE / "cdn_build.json"))
    parser.add_argument("--server", default="http://127.0.0.1:1214")
    parser.add_argument("--listen", help="Override the router listen address for this process")
    parser.add_argument("--log", help="Persistent router log file")
    parser.add_argument("--origin-only", action="store_true", help="Run the download limiter without CDN routing")
    parser.add_argument("--bandwidth-config", type=Path, default=SETTINGS_PATH)
    parser.add_argument("--fixed-rate", type=int, default=512, help="Legacy fixed rate in KiB/s")
    parser.add_argument("--max-connections", type=int, default=4, help="Legacy concurrent download count")
    args = parser.parse_args()

    handlers = [logging.StreamHandler()]
    if args.log:
        from logging.handlers import RotatingFileHandler
        handlers.append(RotatingFileHandler(args.log, maxBytes=2 * MIB, backupCount=3, encoding="utf-8"))
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s", handlers=handlers)
    config = Config(Path(args.config))
    listen = args.listen or (config.get()["redirect"].get("listen", "127.0.0.1:1219")
                             if not args.origin_only else "127.0.0.1:1219")
    host, port = listen.rsplit(":", 1)
    bandwidth = BandwidthController(args.bandwidth_config, defaults=BandwidthSettings(
        fixed_rate_kib=args.fixed_rate, max_connections=args.max_connections))
    server = ThreadingHTTPServer((host, int(port)),
                                 make_handler(config, Quota(), BuildCatalog(Path(args.build)), Routes(),
                                              args.server.rstrip("/"), bandwidth, not args.origin_only))
    bandwidth.start()
    log.info("Listening on %s", listen)
    server.serve_forever()


if __name__ == "__main__":
    main()
