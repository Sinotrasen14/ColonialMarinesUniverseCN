#!/usr/bin/env python3
"""
Uploads or deletes one object in an S3-compatible bucket (Bitiful S4, Cloudflare R2), for the CDN copies.

It replaces the AWS CLI, which on our servers sometimes reported a finished upload that never reached the bucket.
Large files go up in parts, each retried on failure; an optional speed limit spares the server's uplink. The
upload only counts once the bucket reports the object at the file's size; anything else exits non-zero.

    python s3_transfer.py upload FILE --endpoint https://s3.bitiful.net --region cn-east-1 --bucket BUCKET
        --key ss14/NAME --profile s4 [--addressing virtual|path] [--max-mb-per-second 1.5]
    python s3_transfer.py delete --endpoint ... --region ... --bucket ... --key ... --profile ...

Keys come from the AWS CLI profile in %USERPROFILE%\\.aws\\credentials, which setup_cdn_redirect.py writes.
"""
import argparse
import configparser
import datetime
import hashlib
import hmac
import http.client
import os
import re
import sys
import time
import urllib.parse
from pathlib import Path

PART_SIZE = 16 * 1024 * 1024
ATTEMPTS = 5
USER_AGENT = "cmu-ss14-hosting/1.0"


def credentials_file() -> Path:
    return Path(os.environ.get("AWS_SHARED_CREDENTIALS_FILE") or Path.home() / ".aws" / "credentials")


def profile_keys(profile: str) -> tuple[str, str]:
    creds = configparser.ConfigParser(interpolation=None)
    creds.read(credentials_file(), encoding="utf-8")
    if not creds.has_section(profile):
        sys.exit(f"No profile {profile} in {credentials_file()}; run download_proxy.bat to enter the keys.")
    return creds[profile]["aws_access_key_id"], creds[profile]["aws_secret_access_key"]


class Bucket:
    """Signs requests (AWS Signature V4, in headers) and sends them to one bucket."""

    def __init__(self, endpoint: str, region: str, bucket: str, access_key: str, secret_key: str,
                 virtual_host: bool):
        parsed = urllib.parse.urlsplit(endpoint)
        self.scheme = parsed.scheme
        self.host = f"{bucket}.{parsed.netloc}" if virtual_host else parsed.netloc
        self.prefix = "" if virtual_host else "/" + urllib.parse.quote(bucket, safe="~")
        self.region, self.access_key, self.secret_key = region, access_key, secret_key

    def request(self, method: str, key: str, query: dict[str, str] | None = None, body=None,
                length: int = 0, payload_hash: str | None = None, timeout: float = 120) -> tuple[int, dict, bytes]:
        path = self.prefix + "/" + urllib.parse.quote(key, safe="/~")
        query = query or {}
        canonical_query = "&".join(f"{urllib.parse.quote(k, safe='~')}={urllib.parse.quote(v, safe='~')}"
                                   for k, v in sorted(query.items()))
        now = datetime.datetime.now(datetime.timezone.utc)
        amz_date, day = now.strftime("%Y%m%dT%H%M%SZ"), now.strftime("%Y%m%d")
        payload_hash = payload_hash or hashlib.sha256(b"").hexdigest()
        headers = {"host": self.host, "x-amz-content-sha256": payload_hash, "x-amz-date": amz_date}
        signed = ";".join(sorted(headers))
        canonical = "\n".join([method, path, canonical_query,
                               "".join(f"{k}:{headers[k]}\n" for k in sorted(headers)), signed, payload_hash])
        scope = f"{day}/{self.region}/s3/aws4_request"
        to_sign = "\n".join(["AWS4-HMAC-SHA256", amz_date, scope, hashlib.sha256(canonical.encode()).hexdigest()])
        key_bytes = ("AWS4" + self.secret_key).encode()
        for part in (day, self.region, "s3", "aws4_request"):
            key_bytes = hmac.new(key_bytes, part.encode(), hashlib.sha256).digest()
        signature = hmac.new(key_bytes, to_sign.encode(), hashlib.sha256).hexdigest()
        headers["Authorization"] = (f"AWS4-HMAC-SHA256 Credential={self.access_key}/{scope}, "
                                    f"SignedHeaders={signed}, Signature={signature}")
        headers["Content-Length"] = str(length)
        headers["User-Agent"] = USER_AGENT

        connection_type = http.client.HTTPSConnection if self.scheme == "https" else http.client.HTTPConnection
        connection = connection_type(self.host, timeout=timeout)
        try:
            connection.request(method, path + (f"?{canonical_query}" if canonical_query else ""), body=body,
                               headers=headers)
            response = connection.getresponse()
            return response.status, {k.lower(): v for k, v in response.getheaders()}, response.read()
        finally:
            connection.close()


class HttpError(RuntimeError):
    def __init__(self, what: str, status: int, body: bytes):
        super().__init__(f"{what}: HTTP {status} {error_code(body)}")
        self.status = status


def error_code(body: bytes) -> str:
    match = re.search(rb"<Code>([^<]+)</Code>", body)
    return match.group(1).decode() if match else body[:200].decode(errors="replace")


class ThrottledReader:
    """Feeds one part to the connection, keeping the whole upload under the speed limit and showing progress."""

    def __init__(self, data: bytes, progress: "Progress"):
        self.data, self.offset, self.progress = data, 0, progress

    def read(self, size: int = -1) -> bytes:
        size = 64 * 1024 if size is None or size < 0 else min(size, 64 * 1024)
        chunk = self.data[self.offset:self.offset + size]
        self.offset += len(chunk)
        self.progress.sent(len(chunk))
        return chunk


class Progress:
    def __init__(self, total: int, limit_bytes_per_second: float):
        self.total, self.limit, self.done = total, limit_bytes_per_second, 0
        self.started = time.monotonic()
        self.shown = 0.0

    def sent(self, count: int):
        self.done += count
        elapsed = time.monotonic() - self.started
        if self.limit > 0:
            ahead = self.done / self.limit - elapsed
            if ahead > 0:
                time.sleep(ahead)
                elapsed += ahead
        if elapsed - self.shown >= 1 or self.done >= self.total:
            self.shown = elapsed
            rate = self.done / max(elapsed, 0.001)
            left = (self.total - self.done) / rate if rate > 0 else 0
            print(f"\r  {self.done / 1048576:.1f}/{self.total / 1048576:.1f} MiB, {rate / 1048576:.2f} MiB/s, "
                  f"{left / 60:.0f} min left   ", end="", flush=True)

    def undo(self, count: int):
        self.done -= count


def with_retries(what: str, action):
    for attempt in range(1, ATTEMPTS + 1):
        try:
            return action()
        except (OSError, http.client.HTTPException, RuntimeError) as e:
            # A wrong key or missing permission stays wrong; only the network and the server's own trouble pass.
            if isinstance(e, HttpError) and 400 <= e.status < 500 and e.status not in (408, 429):
                raise
            if attempt == ATTEMPTS:
                raise RuntimeError(f"{what} failed {ATTEMPTS} times, last: {e}") from e
            wait = 2 ** attempt
            print(f"\n  {what} failed ({e}); retrying in {wait} s", flush=True)
            time.sleep(wait)


def stored_size(bucket: Bucket, key: str) -> int | None:
    status, headers, _ = with_retries("check", lambda: bucket.request("HEAD", key))
    return int(headers.get("content-length", -1)) if status == 200 else None


def upload(bucket: Bucket, key: str, path: Path, limit_mb: float, force: bool = False):
    size = path.stat().st_size
    # The copies are named after the build, so one already there at the same size is this one: an earlier run
    # may have finished the upload but been stopped before recording it.
    if not force and stored_size(bucket, key) == size:
        print(f"{bucket.host}{bucket.prefix}/{key} is already in the bucket at {size / 1048576:.1f} MiB; "
              "not uploading it again", flush=True)
        return
    progress = Progress(size, limit_mb * 1048576)
    print(f"Uploading {path.name} ({size / 1048576:.1f} MiB) to {bucket.host}{bucket.prefix}/{key}", flush=True)

    def put(query: dict, data: bytes) -> dict:
        reader = ThrottledReader(data, progress)
        try:
            status, headers, body = bucket.request("PUT", key, query, reader, len(data),
                                                   hashlib.sha256(data).hexdigest(), timeout=300)
        except BaseException:
            progress.undo(reader.offset)
            raise
        if status != 200:
            progress.undo(reader.offset)
            raise HttpError("upload", status, body)
        return headers

    with open(path, "rb") as f:
        if size <= PART_SIZE:
            data = f.read()
            with_retries("upload", lambda: put({}, data))
        else:
            def start():
                status, _, body = bucket.request("POST", key, {"uploads": ""})
                if status != 200:
                    raise HttpError("could not start the upload", status, body)
                return body

            match = re.search(rb"<UploadId>([^<]+)</UploadId>", with_retries("start", start))
            if not match:
                raise RuntimeError("could not start the upload: no upload ID in the answer")
            upload_id = match.group(1).decode()
            try:
                parts = []
                number = 0
                while data := f.read(PART_SIZE):
                    number += 1
                    headers = with_retries(f"part {number}",
                                           lambda: put({"partNumber": str(number), "uploadId": upload_id}, data))
                    parts.append((number, headers.get("etag", "")))
                xml = ("<CompleteMultipartUpload>" + "".join(
                    f"<Part><PartNumber>{n}</PartNumber><ETag>{etag}</ETag></Part>" for n, etag in parts)
                       + "</CompleteMultipartUpload>").encode()
                def finish():
                    status, _, body = bucket.request("POST", key, {"uploadId": upload_id}, xml, len(xml),
                                                     hashlib.sha256(xml).hexdigest())
                    # S3 can answer 200 and still report an error in the body.
                    if status != 200 or b"<Error>" in body:
                        raise HttpError("could not finish the upload", status, body)

                with_retries("finish", finish)
            except BaseException:
                bucket.request("DELETE", key, {"uploadId": upload_id})
                raise
    print(flush=True)

    # Only what the bucket reports counts.
    stored = stored_size(bucket, key)
    if stored != size:
        raise RuntimeError(f"the bucket reports {'no object' if stored is None else f'{stored} bytes'} "
                           f"after the upload, not {size} bytes")
    elapsed = time.monotonic() - progress.started
    print(f"Uploaded and checked: {size / 1048576:.1f} MiB in {elapsed / 60:.1f} min", flush=True)


def delete(bucket: Bucket, key: str):
    def attempt():
        status, _, body = bucket.request("DELETE", key)
        if status not in (200, 204, 404):
            raise HttpError("delete", status, body)

    with_retries("delete", attempt)
    print(f"Deleted {bucket.host}{bucket.prefix}/{key}", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("action", choices=["upload", "delete"])
    parser.add_argument("file", nargs="?", help="The file to upload")
    parser.add_argument("--endpoint", required=True)
    parser.add_argument("--region", required=True)
    parser.add_argument("--bucket", required=True)
    parser.add_argument("--key", required=True, help="The object's path in the bucket")
    parser.add_argument("--profile", required=True, help="AWS CLI profile holding the keys")
    parser.add_argument("--addressing", choices=["virtual", "path"], default="virtual")
    parser.add_argument("--max-mb-per-second", type=float, default=0, help="Upload speed limit; 0 for none")
    parser.add_argument("--force", action="store_true", help="Upload even when the bucket already has it")
    args = parser.parse_args()

    bucket = Bucket(args.endpoint, args.region, args.bucket, *profile_keys(args.profile),
                    virtual_host=args.addressing == "virtual")
    try:
        if args.action == "upload":
            if not args.file or not Path(args.file).is_file():
                sys.exit(f"No file to upload: {args.file}")
            upload(bucket, args.key, Path(args.file), args.max_mb_per_second, args.force)
        else:
            delete(bucket, args.key)
    except RuntimeError as e:
        sys.exit(f"\n{args.action} failed: {e}")


if __name__ == "__main__":
    main()
