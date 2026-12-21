#!/usr/bin/env python3
"""
Prepares a full client ZIP for the running server's build and an index of its resource sizes.

Reuse an existing ZIP if it exactly matches the server's ACZ manifest, or package the existing client build
using Content.Packaging. Publish each independently verified CDN in cdn_build.json for cdn_redirect.py.

Every CDN in cdn_redirect.ini must hold the copy under <its prefix><manifest hash>-<ZIP hash>.zip. The upload command
(--upload, or upload in the [prepare] section of cdn_redirect.ini) runs once per build and may chain several
uploads with &&. After a new build's copy is uploaded and live, the delete command in [prepare] removes every
earlier build's copy from the buckets, once links to them have expired; the current copy is never deleted.

download_proxy.bat runs this with --wait on every start. Until it finishes, players download from the server.
--clear disables CDN routing until the next successful preparation.

    python prepare_cdn_first_download.py --wait
"""
import argparse
import configparser
import contextlib
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import time
import urllib.error
import urllib.request
import zipfile
from dataclasses import asdict
from pathlib import Path
from cdn_redirect import DownloadPolicy, TargetZip, configured_manual_zip, manual_object_name, target_signature

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
LOG: Path | None = None


def say(message: str):
    """Shows a step in the window and, with --log, appends it to the log as it happens."""
    print(message, flush=True)
    if LOG:
        with open(LOG, "a", encoding="utf-8") as f:
            f.write(f"{time.strftime('%Y-%m-%d %H:%M:%S')} {message}\n")


def fetch(url: str):
    return urllib.request.urlopen(url, timeout=300)


def manifest_entries(manifest: bytes) -> list[tuple[bytes, str]]:
    lines = manifest.decode("utf-8").splitlines()
    if not lines or lines[0] != "Robust Content Manifest 1":
        raise ValueError("Unknown manifest header")
    entries = []
    for line in lines[1:]:
        digest, path = line.split(" ", 1)
        digest_bytes = bytes.fromhex(digest)
        if len(digest_bytes) != 32 or not path:
            raise ValueError("Invalid manifest entry")
        entries.append((digest_bytes, path))
    if not entries:
        raise ValueError("Empty manifest")
    return entries


def inspect_zip(path: Path, entries: list[tuple[bytes, str]]) -> tuple[list[int], list[int]]:
    """Verify every file against the live manifest and collect sizes and canonical blob indices."""
    sizes = []
    indices = []
    seen = {}
    with zipfile.ZipFile(path) as archive:
        files = [entry.filename for entry in archive.infolist() if not entry.is_dir()]
        if len(files) != len(entries) or set(files) != {name for _, name in entries}:
            raise ValueError("ZIP file list differs from the server manifest")
        for index, (expected, name) in enumerate(entries):
            info = archive.getinfo(name)
            digest = hashlib.blake2b(digest_size=32)
            with archive.open(info) as file:
                for chunk in iter(lambda: file.read(1024 * 1024), b""):
                    digest.update(chunk)
            if digest.digest() != expected:
                raise ValueError(f"ZIP content differs from the server manifest: {name}")
            sizes.append(info.file_size)
            indices.append(seen.setdefault(expected, index))
    return sizes, indices


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as file:
        for chunk in iter(lambda: file.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest().upper()


def describe_zip(path: Path, manifest: bytes, object_name: str = "") -> dict:
    """Validate a locally built ZIP against the live server's manifest before describing its object."""
    inspect_zip(path, manifest_entries(manifest))
    manifest_hash = hashlib.blake2b(manifest, digest_size=32).hexdigest().upper()
    sha256 = sha256_file(path)
    name = manual_object_name(object_name, manifest_hash, sha256)
    return {"manual_manifest_hash": manifest_hash, "manual_zip_hash": sha256,
            "manual_zip_size": path.stat().st_size,
            "manual_zip_name": name, "object_name": name}


def prepare_zip(destination: Path, entries: list[tuple[bytes, str]], dotnet: str) -> tuple[list[int], list[int]]:
    candidates = [destination, ROOT / "bin/Content.Server/Content.Client.zip", ROOT / "release/SS14.Client.zip"]
    partial = destination.with_suffix(".partial")
    for candidate in candidates:
        if not candidate.is_file():
            continue
        try:
            if candidate == destination:
                return inspect_zip(candidate, entries)
            shutil.copyfile(candidate, partial)
            index = inspect_zip(partial, entries)
            partial.replace(destination)
            return index
        except (ValueError, OSError, zipfile.BadZipFile) as error:
            say(f"Ignoring {candidate}: {error}")
            partial.unlink(missing_ok=True)

    # The normal startup batch builds Content.Client and Content.Server, including Content.Packaging.
    # --skip-build uses those exact binaries and --no-wipe-release preserves other release artifacts.
    packaging = ROOT / "bin/Content.Server/Content.Packaging.dll"
    say("Packaging the current client build as a ZIP...")
    subprocess.run([dotnet, str(packaging), "client", "--skip-build", "--no-wipe-release"], cwd=ROOT, check=True)
    generated = ROOT / "release/SS14.Client.zip"
    shutil.copyfile(generated, partial)
    index = inspect_zip(partial, entries)
    partial.replace(destination)
    return index


def write_build(path: Path, build: dict):
    temp = path.with_suffix(".tmp")
    temp.write_text(json.dumps(build, separators=(",", ":")), encoding="ascii")
    os.replace(temp, path)
    say(f"Wrote {path}")


def automatic_targets(ini: configparser.ConfigParser, enabled: list[str]) -> list[str]:
    sections = {"cn": "upload.cn", "default": "upload.r2"}
    return [name for name in enabled if ini.getboolean(sections[name], "auto_upload", fallback=True)]


def transfer_destinations(ini: configparser.ConfigParser, enabled: list[str] | None = None) -> list[dict[str, str]]:
    if not ini.has_section("redirect"):
        return []
    if enabled is None:
        enabled = automatic_targets(ini, DownloadPolicy.load(ini["redirect"]).enabled_targets(ini))
    upload_sections = {"cn": "upload.cn", "default": "upload.r2"}
    if ini.get("prepare", "transfer_mode", fallback="") == "structured":
        return [dict(ini[upload_sections[name]]) for name in enabled]
    configured = [name for name in ("cn", "default") if ini.has_section("target." + name)
                  and (name != "default" or ini.get("upload", "overseas", fallback="r2") != "bitiful")]
    if enabled == configured:
        return []  # Keep the original command for legacy configurations with no disabled CDN.
    destinations = []
    for name in enabled:
        target = dict(ini["target." + name])
        upload = upload_sections[name]
        if ini.has_section(upload):
            target.update(ini[upload])
        if name == "default" and not target.get("endpoint") and target.get("account"):
            from setup_cdn_redirect import r2_endpoint
            target.update(endpoint=r2_endpoint(target["account"]), region="auto", addressing="path", profile="r2")
        target.setdefault("addressing", "virtual")
        if not all(target.get(key) for key in ("endpoint", "region", "bucket", "profile", "addressing")):
            sys.exit("Save the active CDN's upload settings with cdn_manager.bat before publishing only that CDN.")
        destinations.append(target)
    return destinations


def transfer_object(action: str, destinations: list[dict[str, str]], name: str,
                    path: Path | None = None, speed: float = 0):
    for dest in destinations:
        command = [sys.executable, str(HERE / "s3_transfer.py"), action]
        if path is not None:
            command.append(str(path))
        for key in ("endpoint", "region", "bucket", "profile", "addressing"):
            command.extend(["--" + key, dest[key]])
        command.extend(["--key", dest.get("prefix", "") + name])
        if action == "upload":
            command.extend(["--max-mb-per-second", str(speed)])
        subprocess.run(command, check=True)


@contextlib.contextmanager
def publication_lock(path: Path):
    """Only one preparation may write the build and its temporary files at a time."""
    with path.open("a+b") as stream:
        stream.seek(0, os.SEEK_END)
        if stream.tell() == 0:
            stream.write(b"0")
            stream.flush()
        stream.seek(0)
        try:
            if os.name == "nt":
                import msvcrt
                msvcrt.locking(stream.fileno(), msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(stream, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            sys.exit("Another CDN preparation is running; try again when it finishes.")
        yield


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--server", default="http://127.0.0.1:1214",
                        help="The server's own HTTP address (its status.bind), not nginx")
    parser.add_argument("--clear", action="store_true", help="Only clear the published CDN build")
    parser.add_argument("--out-dir", default=str(HERE / "cdn_first_download"),
                        help="Where to keep the generated files")
    parser.add_argument("--upload", help="Command that uploads one file; {file} is its path, {name} its name")
    parser.add_argument("--build", default=str(HERE / "cdn_build.json"), help="Build metadata for cdn_redirect.py")
    parser.add_argument("--dotnet", default=os.environ.get("DOTNET", "dotnet").strip('"'),
                        help="dotnet executable used to package the existing client build")
    parser.add_argument("--config", default=str(HERE / "cdn_redirect.ini"),
                        help="Where to read the upload command from when --upload is not given")
    parser.add_argument("--wait", action="store_true", help="Wait up to 15 minutes for the server to come up")
    parser.add_argument("--log", help="Also append each step, timestamped, to this file")
    parser.add_argument("--hold", action="store_true", help="Wait for Enter before closing the window")
    parser.add_argument("--delete", help="Command that deletes one old copy from the buckets; {name} is its name")
    parser.add_argument("--no-delete", action="store_true", help="Publish without deleting older CDN objects")
    parser.add_argument("--republish", action="store_true", help="Recheck the stored objects even if marked uploaded")
    parser.add_argument("--verify-only", action="store_true", help="Check the existing CDN objects without uploading")
    parser.add_argument("--describe-zip", type=Path, help="Validate a local ZIP and produce its manual CDN descriptor")
    parser.add_argument("--manifest", type=Path, help="Local copy of the server manifest for --describe-zip")
    parser.add_argument("--descriptor", type=Path, help="Write the manual CDN descriptor JSON to this path")
    parser.add_argument("--object-name", default="", help="Existing CDN ZIP filename for --describe-zip (without bucket prefix)")
    parser.add_argument("--delete-delay-minutes", type=float,
                        help="Wait this long after switching builds before deleting old copies "
                             "(default: delete_delay_minutes in the config, or 15)")
    parser.add_argument("--keep-days", type=float,
                        help="Delete other builds' local copies older than this (default: keep_days in the config, or 7)")
    args = parser.parse_args()
    global LOG
    LOG = Path(args.log) if args.log else None
    if args.describe_zip:
        if args.manifest:
            manifest = args.manifest.read_bytes()
        else:
            with fetch(args.server.rstrip("/") + "/manifest.txt") as response:
                manifest = response.read()
        descriptor = describe_zip(args.describe_zip, manifest, args.object_name)
        if args.descriptor:
            write_build(args.descriptor, descriptor)
        else:
            print(json.dumps(descriptor, indent=2))
        return
    with publication_lock(Path(args.build).with_suffix(".lock")):
        cleanup = prepare(args)
    if cleanup:
        delete_old_uploads(*cleanup, build_path=Path(args.build))


def prepare(args):
    ini = configparser.ConfigParser(inline_comment_prefixes=(";", "#"), interpolation=None)
    if Path(args.config).exists():
        with open(args.config, encoding="utf-8") as f:
            ini.read_file(f)
        if not args.upload:
            args.upload = ini.get("prepare", "upload", fallback=None) or None
        if args.keep_days is None:
            args.keep_days = ini.getfloat("prepare", "keep_days", fallback=7)
        if not args.delete:
            args.delete = ini.get("prepare", "delete", fallback=None) or None
        if args.delete_delay_minutes is None:
            args.delete_delay_minutes = ini.getfloat("prepare", "delete_delay_minutes", fallback=15)
    signature = target_signature(ini)
    requested_targets = DownloadPolicy.load(ini["redirect"]).enabled_targets(ini) if ini.has_section("redirect") else []
    auto_targets = automatic_targets(ini, requested_targets)
    destinations = transfer_destinations(ini, auto_targets) if not args.verify_only else []
    structured = ini.get("prepare", "transfer_mode", fallback="") == "structured"
    speed = ini.getfloat("upload", "max_mb_per_second", fallback=0)
    if args.keep_days is None:
        args.keep_days = 7
    if args.delete_delay_minutes is None:
        args.delete_delay_minutes = 15

    build_path = Path(args.build)
    if args.clear:
        write_build(build_path, {})
        return

    server = args.server.rstrip("/")
    say(f"=== Preparing the full CDN ZIP. Waiting for the game server at {server} ...")

    deadline = time.monotonic() + (15 * 60 if args.wait else 0)
    while True:
        try:
            with fetch(server + "/manifest.txt") as r:
                manifest = r.read()
            break
        except OSError as e:
            if time.monotonic() > deadline:
                sys.exit(f"Could not reach the server at {server}: {e}")
            time.sleep(10)
    manifest_hash = hashlib.blake2b(manifest, digest_size=32).hexdigest().upper()
    entries = manifest_entries(manifest)
    say(f"Build {manifest_hash}: {len(entries)} manifest entries")

    out_dir = Path(args.out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    path = out_dir / (manifest_hash + ".zip")
    sizes, blob_indices = prepare_zip(path, entries, args.dotnet)
    zip_hash = sha256_file(path)
    # The ZIP hash also identifies the object's exact bytes if the same manifest is packaged again.
    name = f"{manifest_hash}-{zip_hash}.zip"
    say(f"{path} ({path.stat().st_size / 1048576:.1f} MiB)")
    server_zip = TargetZip(name, zip_hash, path.stat().st_size)
    target_zips = {target: server_zip for target in requested_targets}
    manual_targets = [target for target in requested_targets if target not in auto_targets]
    # Name-and-size-only entries need the operator to confirm each new resource manifest.
    # Keep that confirmation across proxy restarts, which clear the live build metadata.
    confirmations_path = out_dir / "manual_cdn_confirmations.json"
    try:
        confirmations = json.loads(confirmations_path.read_text(encoding="utf-8"))
        if not isinstance(confirmations, dict):
            confirmations = {}
    except (OSError, ValueError):
        confirmations = {}
    pending_confirmations = {}
    own_file_targets = []
    for target in manual_targets:
        try:
            external_zip = configured_manual_zip(ini, target, manifest_hash)
        except (ValueError, configparser.Error) as error:
            say(f"target.{target}: {error}; awaiting a matching manual ZIP descriptor")
            target_zips.pop(target, None)
            continue
        if external_zip is None:
            own_file_targets.append(target)
            external_zip = server_zip
        else:
            section = "upload.cn" if target == "cn" else "upload.r2"
            if not ini.get(section, "manual_manifest_hash", fallback="").strip():
                confirmation = {"manifest_hash": manifest_hash, "target_signature": signature,
                                "zip": asdict(external_zip)}
                if confirmations.get(target) != confirmation and not (args.verify_only or args.republish):
                    say(f"target.{target}: manual ZIP needs confirmation for this build; run Check uploaded resources")
                    target_zips.pop(target, None)
                    continue
                pending_confirmations[target] = confirmation
        target_zips[target] = external_zip
        section = "upload.cn" if target == "cn" else "upload.r2"
        prefix = ini.get(section, "prefix", fallback=ini.get("target." + target, "prefix", fallback=""))
        say(f"Manual upload target.{target}: {prefix}{external_zip.name} ({external_zip.size} bytes)")
    if own_file_targets:
        # A hard link gives the operator the exact object filename without another full ZIP copy.
        manual_file = path.with_name(name)
        if not manual_file.exists():
            try:
                os.link(path, manual_file)
            except OSError:
                manual_file = path
        say(f"Manual upload file: {manual_file}")

    # Both markers and deletion records belong to a particular set of storage destinations.
    marker_id = hashlib.sha256(f"{name}:{signature}:{','.join(auto_targets)}".encode()).hexdigest()
    uploaded = out_dir / f"{manifest_hash}-{marker_id}.uploaded"
    record = out_dir / f"uploaded_builds-{signature}.txt"
    newly_uploaded = False
    if args.verify_only:
        say("Verifying existing objects without uploading.")
    elif uploaded.exists() and not args.republish:
        say("This build was uploaded before; not uploading it again.")
    elif destinations or (args.upload and not structured and (auto_targets or not ini.has_section("redirect"))):
        say("Uploading to the CDNs, progress below:")
        started = time.monotonic()
        failed = False
        if destinations:
            for destination in destinations:
                try:
                    transfer_object("upload", [destination], name, path, speed)
                except (subprocess.CalledProcessError, OSError) as error:
                    say(f"Upload failed for {destination.get('bucket', '?')}: {error}")
                    failed = True
        else:
            try:
                command = args.upload.format(file=str(path), name=name, python=sys.executable, here=f"{HERE}{os.sep}")
                subprocess.run(command, shell=True, check=True)
            except (subprocess.CalledProcessError, OSError) as error:
                say(f"Upload failed: {error}")
                failed = True
        if not failed:
            say(f"Uploaded in {(time.monotonic() - started) / 60:.1f} minutes")
            uploaded.touch()
            newly_uploaded = True
    elif requested_targets:
        say("No upload command ([prepare] upload in cdn_redirect.ini); the copy has to be on the CDNs already.")
    else:
        say("Both CDN targets are disabled; preparing the manifest index only.")

    # One unavailable target must not prevent a verified target from serving the same build.
    ready_targets = []
    if Path(args.config).exists():
        current = configparser.ConfigParser(inline_comment_prefixes=(";", "#"), interpolation=None)
        current.read(args.config, encoding="utf-8")
        if target_signature(current) != signature:
            sys.exit("CDN destinations changed during preparation; publish again")
        for target in requested_targets:
            package = target_zips.get(target)
            if package is None:
                continue
            problems = check_targets(Path(args.config), package.name, package.size, [target])
            if problems:
                for problem in problems:
                    say("  " + problem)
                if target in auto_targets:
                    uploaded.unlink(missing_ok=True)
            else:
                ready_targets.append(target)
        current = configparser.ConfigParser(inline_comment_prefixes=(";", "#"), interpolation=None)
        current.read(args.config, encoding="utf-8")
        if target_signature(current) != signature:
            sys.exit("CDN destinations changed during verification; publish again")

    with fetch(server + "/manifest.txt") as response:
        if hashlib.blake2b(response.read(), digest_size=32).hexdigest().upper() != manifest_hash:
            sys.exit("The server's build changed during preparation; run this again")

    updated_confirmations = {target: confirmation for target, confirmation in pending_confirmations.items()
                             if target in ready_targets and confirmations.get(target) != confirmation}
    if updated_confirmations:
        confirmations.update(updated_confirmations)
        write_build(confirmations_path, confirmations)

    if uploaded.exists():
        write_record(record, [previous for previous in read_record(record) if previous != name] + [name])
    write_build(build_path, {"manifest_hash": manifest_hash, "zip_hash": zip_hash, "zip_name": name,
                             "sizes": sizes, "blob_indices": blob_indices, "target_signature": signature,
                             "ready_targets": ready_targets,
                             "target_zips": {target: asdict(target_zips[target]) for target in ready_targets}})
    say("Done: published CDN targets: " + (", ".join(ready_targets) or "none"))
    pending = [target for target in requested_targets if target not in ready_targets]
    if pending:
        say("Awaiting upload or verification: " + ", ".join(pending))
    remove_old_copies(out_dir, manifest_hash, args.keep_days)

    if not args.verify_only and any(target in auto_targets for target in pending):
        sys.exit("One or more automatic uploads could not be verified; verified targets remain available.")
    configured_targets = ["cn", "default"] if ini.get("upload", "overseas", fallback="r2") == "r2" else ["cn"]
    if (newly_uploaded and not args.no_delete and (args.delete or destinations)
            and ready_targets == configured_targets and auto_targets == configured_targets):
        return record, name, args.delete, args.delete_delay_minutes, destinations


def check_targets(config: Path, name: str, size: int, ready_targets: list[str] | None = None) -> list[str]:
    """Fetches the copy's first byte through a real link from every target in cdn_redirect.ini. A link limited
    to one download is used up by this, which costs nothing."""
    from cdn_redirect import build_link

    ini = configparser.ConfigParser(inline_comment_prefixes=(";", "#"), interpolation=None)
    with open(config, encoding="utf-8") as f:
        ini.read_file(f)
    if ready_targets is None:
        ready_targets = ["cn", "default"]
    problems = []
    for section in ("target." + target for target in ready_targets):
        if not ini.has_section(section):
            continue
        try:
            # Cloudflare (R2 public links) refuses Python's default User-Agent with "error code: 1010".
            request = urllib.request.Request(build_link(ini[section], name),
                                             headers={"Range": "bytes=0-0", "User-Agent": "cmu-ss14-hosting/1.0"})
            with urllib.request.urlopen(request, timeout=30) as r:
                total = (r.headers.get("Content-Range") or "").rpartition("/")[2] or r.headers.get("Content-Length")
        except urllib.error.HTTPError as e:
            code = re.search(rb"<Code>([^<]+)</Code>", e.read() or b"")
            problems.append(f"{section}: HTTP {e.code} {code.group(1).decode() if code else ''}".rstrip())
            continue
        except Exception as e:
            problems.append(f"{section}: {e}")
            continue
        if str(total) != str(size):
            problems.append(f"{section}: the CDN's file is {total} bytes, the copy {size}")
        else:
            say(f"Checked {section}: the CDN serves the copy")
    return problems


def read_record(record: Path) -> list[str]:
    return record.read_text(encoding="utf-8").split() if record.exists() else []


def write_record(record: Path, names: list[str]):
    temp = record.with_suffix(".tmp")
    temp.write_text("".join(n + "\n" for n in names), encoding="utf-8")
    os.replace(temp, record)


def delete_old_uploads(record: Path, current: str, command: str | None, delay_minutes: float,
                       destinations: list[dict[str, str]], build_path: Path):
    """Deletes earlier builds' copies from the buckets, keeping the current one."""
    old = [n for n in read_record(record) if n != current]
    if not old:
        return
    # Links handed out just before the switch still point at the old copy; let them expire first.
    if delay_minutes > 0:
        say(f"Deleting {len(old)} old copies from the buckets in {delay_minutes:g} minutes")
        time.sleep(delay_minutes * 60)
    with publication_lock(build_path.with_suffix(".lock")):
        # A new publication may have taken place while the old links were expiring.
        names = read_record(record)
        build = json.loads(build_path.read_text(encoding="ascii"))
        if (not names or names[-1] != current or build.get("zip_name") != current
                or record.stem != "uploaded_builds-" + build.get("target_signature", "")):
            say("A newer copy was published; skipping old-object cleanup.")
            return
        remaining = [current]
        for name in names[:-1]:
            try:
                if destinations:
                    transfer_object("delete", destinations, name)
                else:
                    subprocess.run(command.format(name=name, python=sys.executable, here=f"{HERE}{os.sep}"),
                                   shell=True, check=True)
                say(f"Deleted {name} from the buckets")
            except subprocess.CalledProcessError:
                say(f"Could not delete {name}; will try again after the next upload")
                remaining.insert(0, name)
        write_record(record, remaining)


def remove_old_copies(out_dir: Path, current: str, keep_days: float):
    """Each build leaves a full-size copy behind. Keep the current one whatever its age."""
    cutoff = time.time() - keep_days * 86400
    for old in out_dir.iterdir():
        if old.name.startswith(current) or old.suffix not in (".bin", ".zip", ".uploaded", ".partial"):
            continue
        if old.stat().st_mtime < cutoff:
            old.unlink()
            say(f"Removed {old.name}, older than {keep_days:g} days")


if __name__ == "__main__":
    code = 0
    try:
        main()
    except SystemExit as e:
        if isinstance(e.code, str):
            say(f"Failed: {e.code}")
        code = e.code if isinstance(e.code, int) else 1
    except subprocess.CalledProcessError as e:
        say(f"Failed: {e.cmd} exited with {e.returncode}")
        code = 1
    except Exception as e:
        say(f"Failed: {e!r}")
        code = 1
    if "--hold" in sys.argv and sys.stdin.isatty():
        input("Press Enter to close this window.")
    sys.exit(code)
