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
    lines = ["rem Saved by setup_download_proxy.py: download_proxy.bat's answers. Run download_proxy.bat to change them."]
    lines += [f'if not defined {key} set "{key}={value}"' for key, value in values.items()]
    try:
        data = ("\r\n".join(lines) + "\r\n").encode(batch_encoding())
    except UnicodeEncodeError:
        sys.exit("路径里有当前控制台代码页无法表示的字符，请换一个只含英文的路径。")
    SAVED.write_bytes(data)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--python", required=True)
    args = parser.parse_args()
    saved = read_saved()

    print("== 下载限速与 CDN 分流设置。方括号里是已保存的值，直接回车沿用。 ==\n")
    while True:
        nginx = cdn.ask("nginx.exe 所在文件夹", saved.get("NGINX_DIR", ""))
        if (Path(nginx) / "nginx.exe").exists():
            break
        print("  这个文件夹里没有 nginx.exe。")
    use_cdn = cdn.ask_yes("新玩家首次下载走 CDN？", saved.get("CDN", "y") == "y")
    if use_cdn and (not cdn.INI.exists() or cdn.ask_yes("修改 CDN 设置（存储桶、密钥等）？", False)):
        print()
        cdn.main()

    write_saved({"NGINX_DIR": nginx, "PYTHON": args.python.strip('"'), "CDN": "y" if use_cdn else "n"})
    print(f"\n已保存 {SAVED}\n")


if __name__ == "__main__":
    try:
        main()
    except (KeyboardInterrupt, EOFError):
        print("\n已取消。")
        sys.exit(1)
