#!/usr/bin/env python3
"""
Asks for the first-download CDN settings and writes cdn_redirect.ini, the AWS CLI profiles holding the keys
(s4 for Bitiful S4, b2 for Backblaze B2) and the upload and delete commands. Every question shows the saved
answer in brackets; Enter keeps it. download_proxy.bat runs this.

Mainland China players get one-download links from Bitiful S4. Everyone else gets B2: public links through
Cloudflare, or time-limited signed links from a private bucket.
"""
import configparser
import getpass
import os
import re
import shutil
import sys
import urllib.error
import urllib.request
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from cdn_redirect import credentials_file, presign_s3_get  # noqa: E402

INI = HERE / "cdn_redirect.ini"
S4_ENDPOINT = "https://s3.bitiful.net"
S4_REGION = "cn-east-1"


def ask(prompt: str, default: str = "") -> str:
    answer = input(f"{prompt} [{default}]: " if default else f"{prompt}: ").strip().strip('"')
    return answer or default


def ask_yes(prompt: str, default: bool) -> bool:
    while True:
        answer = ask(prompt + " (y/n)", "y" if default else "n").lower()
        if answer in ("y", "yes", "n", "no"):
            return answer.startswith("y")


def ask_number(prompt: str, default: str) -> str:
    while True:
        answer = ask(prompt, default)
        if re.fullmatch(r"\d+(\.\d+)?", answer):
            return answer
        print("  请输入数字。")


def ask_secret(prompt: str) -> str:
    while True:
        # Hidden when typed at a console; plain input when piped.
        answer = (getpass.getpass(prompt + ": ") if sys.stdin.isatty() else input(prompt + ": ")).strip()
        if answer:
            return answer


def read_ini(path: Path) -> configparser.ConfigParser:
    ini = configparser.ConfigParser(inline_comment_prefixes=(";", "#"), interpolation=None)
    if path.exists():
        with open(path, encoding="utf-8") as f:
            ini.read_file(f)
    return ini


def get(ini: configparser.ConfigParser, section: str, key: str, default: str = "") -> str:
    return ini.get(section, key, fallback=default) or default


def with_slash(text: str) -> str:
    return text if not text or text.endswith("/") else text + "/"


def b2_region(endpoint: str) -> str:
    match = re.match(r"https?://s3\.([a-z0-9-]+)\.backblazeb2\.com", endpoint)
    return match.group(1) if match else ""


def ask_keys(creds: configparser.ConfigParser, profile: str, what: str, id_name: str, secret_name: str):
    if creds.has_section(profile) and creds[profile].get("aws_access_key_id"):
        key_id = creds[profile]["aws_access_key_id"]
        print(f"  已保存{what}密钥（{key_id[:4]}…）。")
        if not ask_yes(f"  重新输入{what}密钥？", False):
            return
    else:
        print(f"  还没有{what}密钥。输入时不会显示，保存在 {credentials_file()}。")
    if not creds.has_section(profile):
        creds.add_section(profile)
    creds[profile]["aws_access_key_id"] = ask_secret(f"  {id_name}")
    creds[profile]["aws_secret_access_key"] = ask_secret(f"  {secret_name}")


def write_aws_files(creds: configparser.ConfigParser, profiles: dict[str, dict[str, str]]):
    """Saves the keys, and the matching AWS CLI settings for the upload and delete commands."""
    path = credentials_file()
    path.parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        creds.write(f)

    config_path = Path(os.environ.get("AWS_CONFIG_FILE") or path.parent / "config")
    config = configparser.ConfigParser(interpolation=None)
    if config_path.exists():
        config.read(config_path, encoding="utf-8")
    for profile, settings in profiles.items():
        section = f"profile {profile}"
        if config.has_section(section):
            config.remove_section(section)
        config.add_section(section)
        for key, value in settings.items():
            config[section][key] = value
    # Nested s3 settings need indented lines, which ConfigParser does not write.
    with open(config_path, "w", encoding="utf-8") as f:
        for section in config.sections():
            f.write(f"[{section}]\n")
            for key, value in config[section].items():
                lines = value.strip().splitlines()
                if len(lines) > 1 or key == "s3":
                    f.write(f"{key} =\n" + "".join(f"    {line.strip()}\n" for line in lines if line.strip()))
                else:
                    f.write(f"{key} = {value}\n")
            f.write("\n")


def check_keys(label: str, endpoint: str, region: str, bucket: str, prefix: str, key_id: str, secret: str):
    """Signs a GET for a file that does not exist: 404 means the bucket, keys and signing all work."""
    url = presign_s3_get(endpoint, region, bucket, prefix + "cdn-setup-check-missing", key_id, secret, 60, {})
    try:
        urllib.request.urlopen(url, timeout=20)
        print(f"  {label}: 可用。")
    except urllib.error.HTTPError as e:
        if e.code == 404:
            print(f"  {label}: 可用。")
            return
        code = re.search(rb"<Code>([^<]+)</Code>", e.read() or b"")
        print(f"  {label}: 失败，HTTP {e.code} {code.group(1).decode() if code else ''}"
              "（检查桶名、端点和密钥）")
    except OSError as e:
        print(f"  {label}: 连不上 {endpoint}：{e}")


def main():
    old = read_ini(INI)
    creds = configparser.ConfigParser(interpolation=None)
    creds.read(credentials_file(), encoding="utf-8")

    print("== 新玩家首次下载走 CDN：设置。方括号里是已保存的值，直接回车沿用。 ==\n")
    enabled = ask_yes("启用？关掉后所有新玩家都从游戏服务器下载", get(old, "redirect", "enabled", "true") == "true")
    quota = ask_number("每个 IP 每小时最多领取几个下载链接（超过就从游戏服务器下载）",
                       get(old, "redirect", "quota_per_ip", "3"))

    print("\n-- 内地玩家：缤纷云 S4（一次性链接）--")
    s4_bucket = ask("存储桶名", get(old, "target.cn", "bucket"))
    s4_prefix = with_slash(ask("桶内文件夹", get(old, "target.cn", "prefix", "ss14/")))
    s4_max = ask_number("每个链接最多下载几次（0 为不限）", get(old, "target.cn", "max_requests", "1"))
    ask_keys(creds, "s4", "缤纷云", "AccessKey", "SecretKey")

    print("\n-- 其他地区：Backblaze B2 --")
    b2_bucket = ask("存储桶名", get(old, "upload.b2", "bucket", get(old, "target.default", "bucket")))
    b2_endpoint = ask("S3 端点（B2 桶详情页的 Endpoint）",
                      get(old, "upload.b2", "endpoint",
                          get(old, "target.default", "endpoint", "https://s3.us-west-004.backblazeb2.com")))
    if not b2_endpoint.startswith("http"):
        b2_endpoint = "https://" + b2_endpoint
    region = b2_region(b2_endpoint) or ask("区域", get(old, "upload.b2", "region", "us-west-004"))
    b2_prefix = with_slash(ask("桶内文件夹", get(old, "upload.b2", "prefix", get(old, "target.default", "prefix", "ss14/"))))
    mode = ask("下载链接：1 = 公开链接（公开桶，经 Cloudflare）  2 = 签名链接（私有桶，约 10 分钟有效）",
               "2" if get(old, "target.default", "type") == "s3" else "1")
    public_url = ""
    if mode != "2":
        public_url = with_slash(ask(f"公开下载地址：桶内文件夹 {b2_prefix} 对应的网址",
                                    get(old, "target.default", "base_url")))
    ask_keys(creds, "b2", "B2", "keyID", "applicationKey")

    print("\n-- 上传 --")
    speed = ask_number("上传限速，MB/s（0 为不限；会占用服务器上行，游戏可能卡）",
                       get(old, "upload", "max_mb_per_second", "0"))

    bandwidth = f"max_bandwidth = {speed}MB/s\n" if float(speed) > 0 else ""
    # Newer AWS CLIs add checksum headers that some S3-compatible stores reject.
    common = {"request_checksum_calculation": "when_required", "response_checksum_validation": "when_required"}
    write_aws_files(creds, {
        "s4": {"region": S4_REGION, **common, "s3": "addressing_style = virtual\n" + bandwidth},
        "b2": {"region": region, **common, "s3": bandwidth or "addressing_style = auto\n"},
    })

    s4_cp = f'aws s3 cp "{{file}}" s3://{s4_bucket}/{s4_prefix}{{name}} --endpoint-url {S4_ENDPOINT} --profile s4'
    b2_cp = f'aws s3 cp "{{file}}" s3://{b2_bucket}/{b2_prefix}{{name}} --endpoint-url {b2_endpoint} --profile b2'
    s4_rm = f"aws s3 rm s3://{s4_bucket}/{s4_prefix}{{name}} --endpoint-url {S4_ENDPOINT} --profile s4"
    b2_rm = f"aws s3 rm s3://{b2_bucket}/{b2_prefix}{{name}} --endpoint-url {b2_endpoint} --profile b2"
    if mode == "2":
        default_target = (f"type = s3\nendpoint = {b2_endpoint}\nregion = {region}\nbucket = {b2_bucket}\n"
                          f"prefix = {b2_prefix}\naddressing = virtual\nexpires = 600\nexpires_jitter = 60\n"
                          "max_requests = 0\nprofile = b2\n")
    else:
        default_target = f"type = static\nbase_url = {public_url}\n"

    INI.write_text(f"""; Written by setup_cdn_redirect.py; run download_proxy.bat to change it.
; Keys are in the AWS CLI profiles s4 and b2 ({credentials_file()}), not here.

[redirect]
enabled = {'true' if enabled else 'false'}
listen = {get(old, 'redirect', 'listen', '127.0.0.1:1219')}
quota_per_ip = {quota}
quota_window_minutes = {get(old, 'redirect', 'quota_window_minutes', '60')}

; Mainland China: Bitiful S4, one-download links.
[target.cn]
type = s3
endpoint = {S4_ENDPOINT}
region = {S4_REGION}
bucket = {s4_bucket}
prefix = {s4_prefix}
addressing = virtual
expires = 600
expires_jitter = 60
max_requests = {s4_max}
max_requests_param = x-bitiful-max-requests
profile = s4

; Everyone else: Backblaze B2.
[target.default]
{default_target}
; Where the B2 copies go, for the commands below.
[upload.b2]
bucket = {b2_bucket}
endpoint = {b2_endpoint}
region = {region}
prefix = {b2_prefix}

[upload]
max_mb_per_second = {speed}

[prepare]
upload = {s4_cp} && {b2_cp}
delete = {s4_rm} && {b2_rm}
delete_delay_minutes = {get(old, 'prepare', 'delete_delay_minutes', '15')}
keep_days = {get(old, 'prepare', 'keep_days', '7')}
""", encoding="utf-8")
    print(f"\n已保存 {INI}")

    print("\n检查密钥：")
    check_keys("缤纷云", S4_ENDPOINT, S4_REGION, s4_bucket, s4_prefix,
               creds["s4"]["aws_access_key_id"], creds["s4"]["aws_secret_access_key"])
    check_keys("B2", b2_endpoint, region, b2_bucket, b2_prefix,
               creds["b2"]["aws_access_key_id"], creds["b2"]["aws_secret_access_key"])
    if not shutil.which("aws"):
        print("\n注意：没找到 AWS CLI，无法上传。安装：https://awscli.amazonaws.com/AWSCLIV2.msi")


if __name__ == "__main__":
    try:
        main()
    except (KeyboardInterrupt, EOFError):
        print("\n已取消，没有保存。")
        sys.exit(1)
