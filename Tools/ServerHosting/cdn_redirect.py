#!/usr/bin/env python3
"""
Sends new players' first client download to a CDN, with a link made for that one request.

nginx hands this service only the one request a launcher with no content makes (see nginx.conf), with headers:
    X-CDN-File       the object name of the current build's first-download copy
    X-CDN-Mainland   1 for mainland China addresses, else 0
    X-Real-IP        the player's address
It answers 303 to the target's link, or 418 to have nginx serve the download from the game server instead:
when redirects are off, the address has used up its quota, or anything goes wrong.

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
import threading
import time
import urllib.parse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

HERE = Path(__file__).resolve().parent
log = logging.getLogger("cdn_redirect")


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
            mtime = self.path.stat().st_mtime
            if mtime != self._mtime:
                parser = configparser.ConfigParser(inline_comment_prefixes=(";", "#"), interpolation=None)
                with open(self.path, encoding="utf-8") as f:
                    parser.read_file(f)
                self._parser, self._mtime = parser, mtime
                log.info("Loaded %s", self.path)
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


def make_handler(config: Config, quota: Quota):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, format, *args):
            pass

        def _answer(self, status: int, location: str | None = None):
            self.send_response(status)
            if location:
                self.send_header("Location", location)
            self.send_header("Cache-Control", "no-store")
            self.send_header("Content-Length", "0")
            self.end_headers()

        def do_GET(self):
            self._answer(200 if self.path == "/health" else 404)

        def do_POST(self):
            # nginx keeps the body for a fallback; it is not needed here.
            length = int(self.headers.get("Content-Length") or 0)
            while length > 0:
                chunk = self.rfile.read(min(length, 1 << 16))
                if not chunk:
                    break
                length -= len(chunk)

            address = self.headers.get("X-Real-IP", self.client_address[0])
            name = self.headers.get("X-CDN-File", "")
            mainland = self.headers.get("X-CDN-Mainland") == "1"
            try:
                ini = config.get()
                settings = ini["redirect"]
                if not settings.getboolean("enabled", True) or not name:
                    return self._answer(418)
                if not quota.take(address, settings.getint("quota_per_ip", 3),
                                  settings.getfloat("quota_window_minutes", 60) * 60):
                    log.info("%s is over its quota; serving from the game server", address)
                    return self._answer(418)
                section = "target.cn" if mainland and ini.has_section("target.cn") else "target.default"
                if not ini.has_section(section):
                    return self._answer(418)
                link = build_link(ini[section], name)
                # Never log the signed link itself.
                log.info("%s -> %s", address, section)
                self._answer(303, link)
            except Exception:
                log.exception("Could not make a link for %s; serving from the game server", address)
                self._answer(418)

    return Handler


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--config", default=str(HERE / "cdn_redirect.ini"))
    args = parser.parse_args()

    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s")
    config = Config(Path(args.config))
    listen = config.get()["redirect"].get("listen", "127.0.0.1:1219")
    host, port = listen.rsplit(":", 1)
    server = ThreadingHTTPServer((host, int(port)), make_handler(config, Quota()))
    log.info("Listening on %s", listen)
    server.serve_forever()


if __name__ == "__main__":
    main()
