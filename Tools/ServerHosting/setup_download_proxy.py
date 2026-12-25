#!/usr/bin/env python3
"""
Asks download_proxy.bat's settings and saves them in download_proxy.local.cmd, which download_proxy.bat and
update_and_run_server.bat load. Every question shows the saved answer in brackets; Enter keeps it. With the CDN
redirect on, it goes on to setup_cdn_redirect.py's questions.

    python setup_download_proxy.py --python <the Python command download_proxy.bat uses>
"""
import argparse
import ctypes
import re
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import setup_cdn_redirect as cdn  # noqa: E402

SAVED = HERE / "download_proxy.local.cmd"
LOCAL_NGINX = HERE / "nginx.local.conf"


def batch_encoding() -> str:
    """cmd reads batch files in the console's code page."""
    try:
        return f"cp{ctypes.windll.kernel32.GetConsoleOutputCP() or ctypes.windll.kernel32.GetOEMCP()}"
    except AttributeError:
        return "utf-8"


def read_saved() -> dict[str, str]:
    if not SAVED.exists():
        return {}
    text = SAVED.read_bytes().decode(batch_encoding(), errors="replace")
    return dict(re.findall(r'set "(\w+)=([^"]*)"', text))


def write_saved(values: dict[str, str]):
    lines = ["rem Download proxy settings. Edit with cdn_manager.bat or download_proxy.bat."]
    lines += [f'if not defined {key} set "{key}={value}"' for key, value in values.items()]
    try:
        data = ("\r\n".join(lines) + "\r\n").encode(batch_encoding())
    except UnicodeEncodeError:
        sys.exit("路径里有当前控制台代码页无法表示的字符，请换一个只含英文的路径。")
    temp = SAVED.with_suffix(".tmp")
    temp.write_bytes(data)
    temp.replace(SAVED)


def render_nginx(values: dict[str, str]):
    """Regenerate the local nginx configuration from the versioned template."""
    import os

    defaults = {"PORT": "1212", "STATUS_PORT": "1214", "ROUTER_PORT": "1219",
                "DOWNLOAD_RATE": "512", "DOWNLOAD_CONNECTIONS": "4"}
    settings = {key: int(os.environ.get(key) or values.get(key) or default) for key, default in defaults.items()}
    ports = [settings[key] for key in ("PORT", "STATUS_PORT", "ROUTER_PORT")]
    if any(not 1 <= port <= 65535 for port in ports) or len(set(ports)) != 3:
        raise ValueError("代理端口必须为三个不同的 1–65535 之间的端口。")
    if settings["DOWNLOAD_RATE"] < 0 or settings["DOWNLOAD_CONNECTIONS"] < 1:
        raise ValueError("下载限速不得为负，并发数必须至少为 1。")
    template = (HERE / "nginx.conf").read_text(encoding="utf-8")
    substitutions = {"listen 1212;": f'listen {settings["PORT"]};',
                     "127.0.0.1:1214": f'127.0.0.1:{settings["STATUS_PORT"]}',
                     "127.0.0.1:1219": f'127.0.0.1:{settings["ROUTER_PORT"]}',
                     "limit_rate 512k;": f'limit_rate {settings["DOWNLOAD_RATE"]}k;',
                     "limit_conn downloads 4;": f'limit_conn downloads {settings["DOWNLOAD_CONNECTIONS"]};'}
    # Apply all replacements at once so swapping two ports cannot replace a value twice.
    template = re.sub("|".join(re.escape(key) for key in substitutions),
                      lambda match: substitutions[match.group()], template)
    temp = LOCAL_NGINX.with_suffix(".tmp")
    temp.write_text(template, encoding="utf-8")
    temp.replace(LOCAL_NGINX)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--python")
    parser.add_argument("--render-nginx", action="store_true")
    args = parser.parse_args()
    saved = read_saved()
    if args.render_nginx:
        render_nginx(saved)
        return
    if not args.python:
        parser.error("--python is required for interactive setup")

    print("== 下载限速与 CDN 分流设置。方括号里是已保存的值，直接回车沿用。 ==\n")
    while True:
        nginx = cdn.ask("nginx.exe 所在文件夹", saved.get("NGINX_DIR", ""))
        if (Path(nginx) / "nginx.exe").exists():
            break
        print("  这个文件夹里没有 nginx.exe。")
    use_cdn = cdn.ask_yes("大体积下载重连后走 CDN？", saved.get("CDN", "y") == "y")
    if use_cdn and (not cdn.INI.exists() or cdn.ask_yes("修改 CDN 设置（存储桶、密钥等）？", False)):
        print()
        cdn.main()

    saved.update({"NGINX_DIR": nginx, "PYTHON": args.python.strip('"'), "CDN": "y" if use_cdn else "n"})
    write_saved(saved)
    print(f"\n已保存 {SAVED}\n")


if __name__ == "__main__":
    try:
        main()
    except (KeyboardInterrupt, EOFError):
        print("\n已取消。")
        sys.exit(1)
