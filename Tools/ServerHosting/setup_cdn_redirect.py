#!/usr/bin/env python3
"""
Asks for the CDN reconnect settings and writes cdn_redirect.ini, the AWS CLI profiles holding the keys
(s4 for Bitiful S4, r2 for Cloudflare R2) and the upload and delete commands. Every question shows the saved
answer in brackets; Enter keeps it. download_proxy.bat runs this.

Mainland China players get one-download links from Bitiful S4. Everyone else gets Cloudflare R2: time-limited
signed links from a private bucket, or public links through the bucket's custom domain or r2.dev.
"""
import configparser
import getpass
import os
import re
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


def ask_key_part(prompt: str, hidden: bool) -> str:
    """A key ID (shown, so it can be checked) or a secret (hidden). Keys are letters, digits and a few symbols."""
    while True:
        if hidden and sys.stdin.isatty():
            # Ctrl+V does not paste at a hidden Windows prompt: it types an invisible control character.
            answer = getpass.getpass(f"{prompt}（输入不显示；粘贴请点右键，Ctrl+V 无效）: ").strip()
        else:
            answer = input(f"{prompt}: ").strip()
        if not answer:
            continue
        if any(not c.isprintable() or c.isspace() for c in answer):
            print("  里面有空格或看不见的字符（多半是按了 Ctrl+V），请重新输入，粘贴请点右键。")
            continue
        if hidden:
            print(f"  已输入 {len(answer)} 个字符。")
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


def r2_endpoint(account_or_url: str) -> str:
    """R2's S3 endpoint for an account ID; a full URL (say, an EU jurisdiction endpoint) is kept as given."""
    text = account_or_url.strip().rstrip("/")
    if text.startswith("http"):
        return text
    return f"https://{text}.r2.cloudflarestorage.com"


def ask_keys(creds: configparser.ConfigParser, profile: str, what: str, id_name: str, secret_name: str,
             force: bool = False):
    if not force and creds.has_section(profile) and creds[profile].get("aws_access_key_id"):
        print(f"  已保存{what}密钥：{id_name} {creds[profile]['aws_access_key_id']}")
        if not ask_yes(f"  重新输入{what}密钥？", False):
            return
    elif not force:
        print(f"  还没有{what}密钥，保存在 {credentials_file()}。")
    if not creds.has_section(profile):
        creds.add_section(profile)
    creds[profile]["aws_access_key_id"] = ask_key_part(f"  {id_name}", hidden=False)
    creds[profile]["aws_secret_access_key"] = ask_key_part(f"  {secret_name}", hidden=True)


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


KEY_ERRORS = {
    "InvalidAccessKeyId": "AccessKey 不对",
    "SignatureDoesNotMatch": "SecretKey 不对",
    "AccessDenied": "密钥没有这个桶的权限",
    "NoSuchBucket": "没有这个存储桶",
}


def check_keys(label: str, endpoint: str, region: str, bucket: str, prefix: str, key_id: str, secret: str,
               virtual_host: bool = True) -> str | None:
    """Signs a GET for a file that does not exist: 404 means the bucket, keys and signing all work.
    Returns the S3 error code on failure, else None."""
    url = presign_s3_get(endpoint, region, bucket, prefix + "cdn-setup-check-missing", key_id, secret, 60, {},
                         virtual_host=virtual_host)
    try:
        # Cloudflare refuses Python's default User-Agent with "error code: 1010".
        urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "cmu-ss14-hosting/1.0"}), timeout=20)
    except urllib.error.HTTPError as e:
        if e.code != 404:
            match = re.search(rb"<Code>([^<]+)</Code>", e.read() or b"")
            code = match.group(1).decode() if match else f"HTTP {e.code}"
            print(f"  {label}: 失败，{code}（{KEY_ERRORS.get(code, '检查桶名、端点和密钥')}）")
            return code
    except OSError as e:
        print(f"  {label}: 连不上 {endpoint}（检查账户 ID 或端点，以及服务器能否访问它）：{e}")
        return "unreachable"
    print(f"  {label}: 可用。")
    return None


def main():
    old = read_ini(INI)
    creds = configparser.ConfigParser(interpolation=None)
    creds.read(credentials_file(), encoding="utf-8")

    print("== 大体积下载重连后走 CDN：设置。方括号里是已保存的值，直接回车沿用。 ==\n")
    enabled = ask_yes("启用？关掉后所有玩家都从游戏服务器下载", get(old, "redirect", "enabled", "true") == "true")
    threshold = ask_number("单次缺失资源的未压缩大小阈值（MiB，超过需重连；全量下载始终需重连）",
                           get(old, "redirect", "download_threshold_mib", "150"))
    max_origin = str(int(float(ask_number("最多几人同时从游戏服务器下载资源（超过的人重连后走 CDN；0 为不启用）",
                                          get(old, "redirect", "max_origin_downloads", "0")))))
    reconnect_window = ask_number("IP 分流记录保留时间（分钟）", get(old, "redirect", "reconnect_window_minutes", "10"))
    quota = ask_number("每个 IP 每小时最多领取几个下载链接（超过就从游戏服务器下载）",
                       get(old, "redirect", "quota_per_ip", "3"))

    print("\n-- 内地玩家：缤纷云 S4（一次性链接）--")
    s4_bucket = ask("存储桶名", get(old, "target.cn", "bucket"))
    s4_prefix = with_slash(ask("桶内文件夹", get(old, "target.cn", "prefix", "ss14/")))
    s4_max = ask_number("每个链接最多下载几次（0 为不限）", get(old, "target.cn", "max_requests", "1"))
    ask_keys(creds, "s4", "缤纷云", "AccessKey", "SecretKey")

    print("\n-- 其他地区 --")
    overseas = ""
    while overseas not in ("1", "2"):
        overseas = ask("其他地区玩家用哪个 CDN：1 = Cloudflare R2  2 = 也用缤纷云（不上传到 R2）",
                       "2" if get(old, "upload", "overseas") == "bitiful" else "1")
    use_r2 = overseas == "1"

    # The R2 settings are kept while R2 is off, so turning it back on asks with them as defaults.
    r2_account = get(old, "upload.r2", "account")
    r2_bucket = get(old, "upload.r2", "bucket")
    r2_prefix = get(old, "upload.r2", "prefix", "ss14/")
    old_link = get(old, "upload.r2", "link", "public" if get(old, "target.default", "type") == "static" else "signed")
    mode = "2" if old_link == "public" else "1"
    public_url = get(old, "upload.r2", "public_url", get(old, "target.default", "base_url"))
    if use_r2:
        print("\n-- 其他地区：Cloudflare R2 --")
        r2_account = ask("账户 ID（Cloudflare 控制台 R2 页面上的 Account ID；也可以直接填完整的 S3 端点网址）", r2_account)
        r2_bucket = ask("存储桶名", r2_bucket)
        r2_prefix = with_slash(ask("桶内文件夹", r2_prefix))
        mode = ""
        while mode not in ("1", "2"):
            mode = ask("下载链接：1 = 签名链接（桶保持私有，约 10 分钟有效，推荐）  "
                       "2 = 公开链接（桶绑定了自定义域名或开启了 r2.dev）", "2" if old_link == "public" else "1")
        if mode == "2":
            public_url = with_slash(ask(f"公开下载地址：桶内文件夹 {r2_prefix} 对应的网址，例如 https://dl.你的域名/{r2_prefix}",
                                        public_url))
        print("  R2 密钥：Cloudflare 控制台 R2 →「管理 API 令牌」创建，权限选「对象读和写」、只给这个桶。")
        ask_keys(creds, "r2", "R2", "Access Key ID", "Secret Access Key")
    r2_url = r2_endpoint(r2_account) if r2_account else ""

    print("\n-- 大陆 IP 列表 --")
    ip_source = ask("APNIC 列表（delegated-apnic-latest）的下载地址；服务器访问 APNIC 不稳定时，填自己存放的副本",
                    get(old, "ip_ranges", "source", "https://ftp.apnic.net/stats/apnic/delegated-apnic-latest"))

    print("\n-- 上传 --")
    speed = ask_number("上传限速，MB/s（0 为不限；会占用服务器上行，游戏可能卡）",
                       get(old, "upload", "max_mb_per_second", "0"))

    # The AWS CLI's newer transfer client cannot limit speed; name the classic one rather than be warned each time.
    bandwidth = (f"max_bandwidth = {speed}MB/s\npreferred_transfer_client = classic\n"
                 if float(speed) > 0 else "")
    # Newer AWS CLIs add checksum headers that some S3-compatible stores reject.
    common = {"request_checksum_calculation": "when_required", "response_checksum_validation": "when_required"}
    write_aws_files(creds, {
        "s4": {"region": S4_REGION, **common, "s3": "addressing_style = virtual\n" + bandwidth},
        "r2": {"region": "auto", **common, "s3": "addressing_style = path\n" + bandwidth},
    })

    # s3_transfer.py rather than the AWS CLI, which reported uploads that never reached the buckets.
    # prepare_cdn_first_download.py fills in {python}, {here}, {file} and {name}.
    transfer = '"{python}" "{here}s3_transfer.py"'
    limit = f" --max-mb-per-second {speed}" if float(speed) > 0 else ""
    s4_dest = (f"--endpoint {S4_ENDPOINT} --region {S4_REGION} --bucket {s4_bucket} --key {s4_prefix}{{name}} "
               "--profile s4 --addressing virtual")
    r2_dest = (f"--endpoint {r2_url} --region auto --bucket {r2_bucket} --key {r2_prefix}{{name}} "
               "--profile r2 --addressing path")
    s4_cp = f'{transfer} upload "{{file}}" {s4_dest}{limit}'
    r2_cp = f'{transfer} upload "{{file}}" {r2_dest}{limit}'
    s4_rm = f"{transfer} delete {s4_dest}"
    r2_rm = f"{transfer} delete {r2_dest}"
    s4_target = (f"type = s3\nendpoint = {S4_ENDPOINT}\nregion = {S4_REGION}\nbucket = {s4_bucket}\n"
                 f"prefix = {s4_prefix}\naddressing = virtual\nexpires = 600\nexpires_jitter = 60\n"
                 f"max_requests = {s4_max}\nmax_requests_param = x-bitiful-max-requests\nprofile = s4\n")
    if not use_r2:
        default_target, default_note = s4_target, "Everyone else: Bitiful S4 as well; R2 is off."
        upload_command, delete_command = s4_cp, s4_rm
    else:
        default_note = "Everyone else: Cloudflare R2."
        upload_command, delete_command = f"{s4_cp} && {r2_cp}", f"{s4_rm} && {r2_rm}"
        if mode == "1":
            # R2 has no per-link download limit; its egress is free either way.
            default_target = (f"type = s3\nendpoint = {r2_url}\nregion = auto\nbucket = {r2_bucket}\n"
                              f"prefix = {r2_prefix}\naddressing = path\nexpires = 600\nexpires_jitter = 60\n"
                              "max_requests = 0\nprofile = r2\n")
        else:
            default_target = f"type = static\nbase_url = {public_url}\n"

    INI.write_text(f"""; Written by setup_cdn_redirect.py; run download_proxy.bat to change it.
; Keys are in the AWS CLI profiles s4 and r2 ({credentials_file()}), not here.

[redirect]
enabled = {'true' if enabled else 'false'}
route_mode = {get(old, 'redirect', 'route_mode', 'auto')}
cn_route = {get(old, 'redirect', 'cn_route', 'enabled')}
default_route = {get(old, 'redirect', 'default_route', 'enabled')}
pause_message = {get(old, 'redirect', 'pause_message', '资源下载暂时不可用，请稍后重新连接服务器。')}
listen = {get(old, 'redirect', 'listen', '127.0.0.1:1219')}
quota_per_ip = {quota}
quota_window_minutes = {get(old, 'redirect', 'quota_window_minutes', '60')}
download_threshold_mib = {threshold}
max_origin_downloads = {max_origin}
reconnect_window_minutes = {reconnect_window}

; Mainland China: Bitiful S4, one-download links.
[target.cn]
{s4_target}
; {default_note}
[target.default]
{default_target}
; R2's settings, kept while it is off.
[upload.cn]
auto_upload = {get(old, 'upload.cn', 'auto_upload', 'true')}
manual_manifest_hash = {get(old, 'upload.cn', 'manual_manifest_hash')}
manual_zip_hash = {get(old, 'upload.cn', 'manual_zip_hash')}
manual_zip_size = {get(old, 'upload.cn', 'manual_zip_size')}
manual_zip_name = {get(old, 'upload.cn', 'manual_zip_name')}

[upload.r2]
auto_upload = {get(old, 'upload.r2', 'auto_upload', 'true')}
manual_manifest_hash = {get(old, 'upload.r2', 'manual_manifest_hash')}
manual_zip_hash = {get(old, 'upload.r2', 'manual_zip_hash')}
manual_zip_size = {get(old, 'upload.r2', 'manual_zip_size')}
manual_zip_name = {get(old, 'upload.r2', 'manual_zip_name')}
account = {r2_account}
bucket = {r2_bucket}
prefix = {r2_prefix}
link = {'public' if mode == '2' else 'signed'}
public_url = {public_url}

[ip_ranges]
; APNIC's delegation file, for update_cn_ip_ranges.py; mainland addresses go to target.cn.
source = {ip_source}

[upload]
; r2 or bitiful: the CDN for players outside mainland China.
overseas = {'r2' if use_r2 else 'bitiful'}
max_mb_per_second = {speed}

[prepare]
upload = {upload_command}
delete = {delete_command}
delete_delay_minutes = {get(old, 'prepare', 'delete_delay_minutes', '15')}
keep_days = {get(old, 'prepare', 'keep_days', '7')}
""", encoding="utf-8")
    print(f"\n已保存 {INI}")

    print("\n检查密钥：")
    checks = [
        ("缤纷云", "s4", "AccessKey", "SecretKey",
         lambda: check_keys("缤纷云", S4_ENDPOINT, S4_REGION, s4_bucket, s4_prefix,
                            creds["s4"]["aws_access_key_id"], creds["s4"]["aws_secret_access_key"])),
    ]
    if use_r2:
        checks.append(("R2", "r2", "Access Key ID", "Secret Access Key",
                       lambda: check_keys("R2", r2_url, "auto", r2_bucket, r2_prefix,
                                          creds["r2"]["aws_access_key_id"], creds["r2"]["aws_secret_access_key"],
                                          virtual_host=False)))
    for what, profile, id_name, secret_name, check in checks:
        while check() in ("InvalidAccessKeyId", "SignatureDoesNotMatch") and ask_yes(f"  重新输入{what}密钥？", True):
            ask_keys(creds, profile, what, id_name, secret_name, force=True)
            write_aws_files(creds, {})


if __name__ == "__main__":
    try:
        main()
    except (KeyboardInterrupt, EOFError):
        print("\n已取消，没有保存。")
        sys.exit(1)
