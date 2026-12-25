#!/usr/bin/env python3
"""Desktop editor for the download proxy and CDN configuration."""
import configparser
import contextlib
import http.client
import io
import json
import math
import os
import re
import subprocess
import sys
import threading
import time
import tkinter as tk
from pathlib import Path
from tkinter import filedialog, messagebox, ttk
from urllib.parse import urlsplit

import setup_cdn_redirect as cdn
import setup_download_proxy as proxy
from cdn_redirect import CLEAR_ROUTES_PATH, BuildCatalog, DownloadPolicy, manual_object_name, target_signature
from download_bandwidth import BandwidthSettings, SETTINGS_PATH, STATUS_PATH


HERE = cdn.HERE
GENERAL = (
    ("download_threshold_mib", "缺失资源阈值 (MiB)", "150"),
    ("max_origin_downloads", "游戏服务器同时下载人数上限 (超过则走 CDN，0 = 不启用)", "0"),
    ("reconnect_window_minutes", "重连记录有效时间 (分钟)", "10"),
    ("quota_per_ip", "每 IP 链接配额", "3"),
    ("quota_window_minutes", "配额周期 (分钟)", "60"),
)
UPLOAD = (("max_mb_per_second", "上传限速 (MB/s，0 = 不限)", "0"),)
PREPARE = (
    ("keep_days", "本地旧资源保留 (天)", "7"),
    ("delete_delay_minutes", "旧 CDN 对象删除延迟 (分钟)", "15"),
)
PROXY = (
    ("NGINX_DIR", "nginx.exe 所在文件夹", ""),
    ("PYTHON", "Python 可执行文件", sys.executable),
    ("PORT", "游戏 / HTTP 公共端口", "1212"),
    ("STATUS_PORT", "游戏 HTTP 内部端口", "1214"),
    ("ROUTER_PORT", "分流服务内部端口", "1219"),
    ("DOWNLOAD_RATE", "单连接下载限速 (KiB/s，0 = 不限)", "512"),
    ("DOWNLOAD_CONNECTIONS", "最大并发下载数", "4"),
)
PLATFORM = (
    ("auto_upload", "本服务器自动上传（true/false）"),
    ("endpoint", "S3 端点网址 / R2 Account ID"),
    ("region", "区域"), ("bucket", "存储桶"), ("prefix", "桶内文件夹"),
    ("addressing", "S3 地址格式"), ("link", "下载方式"),
    ("public_url", "公开下载地址 (含桶内文件夹)"),
    ("expires", "签名有效时间 (秒)"), ("expires_jitter", "签名时间随机范围 (秒)"),
    ("max_requests", "每链接下载次数 (0 = 不限)"),
    ("max_requests_param", "下载次数限制参数"),
    ("profile", "AWS 密钥配置名"),
    ("key_id", "新 Access Key ID"), ("secret", "新 Secret Access Key"),
)
MANUAL_ZIP_FIELDS = (
    ("manual_manifest_hash", "独立 ZIP 资源清单哈希（可选）"),
    ("manual_zip_hash", "独立 ZIP SHA256（可选）"),
    ("manual_zip_size", "独立 ZIP 文件大小 (字节)"),
    ("manual_zip_name", "对象文件名（留空自动生成）"),
)
ROUTE_MODES = {"自动（按地区及缺失资源大小）": "auto", "全部从游戏服务器下载": "origin",
               "全部使用国内 CDN": "cn", "全部使用海外 CDN": "default"}
CDN_ACTIONS = {"启用": "enabled", "禁用，转到另一个 CDN": "other",
               "禁用，转到游戏服务器": "origin", "禁用，提示暂时无法下载": "blocked"}
BANDWIDTH_MODES = {"固定限速": "fixed", "动态限速": "dynamic"}


def choice_label(choices, value):
    return next((label for label, code in choices.items() if code == value), next(iter(choices)))


def apply_policy(ini, values):
    if not ini.has_section("redirect"):
        ini.add_section("redirect")
    message = values["pause_message"].strip()
    if not message:
        raise ValueError("请填写暂停下载时的提示。")
    ini["redirect"].update(route_mode=ROUTE_MODES[values["route_mode"]],
                           cn_route=CDN_ACTIONS[values["cn_route"]],
                           default_route=CDN_ACTIONS[values["default_route"]],
                           pause_message=message)


def platform_values(ini, domestic):
    upload = "upload.cn" if domestic else "upload.r2"
    target = "target.cn" if domestic else "target.default"
    if not domestic and cdn.get(ini, "upload", "overseas") == "bitiful":
        target = "upload.r2"
    defaults = {"auto_upload": "true", "endpoint": cdn.S4_ENDPOINT if domestic else "", "region": cdn.S4_REGION if domestic else "auto",
                "bucket": "", "prefix": "ss14/", "addressing": "virtual" if domestic else "path",
                "link": "signed", "public_url": "", "expires": "600", "expires_jitter": "60",
                "max_requests": "1" if domestic else "0",
                "max_requests_param": "x-bitiful-max-requests" if domestic else "",
                "profile": "s4" if domestic else "r2", "key_id": "", "secret": "",
                "manual_manifest_hash": "", "manual_zip_hash": "", "manual_zip_size": "", "manual_zip_name": ""}
    result = {key: ini.get(upload, key, fallback=ini.get(target, key, fallback=default))
              for key, default in defaults.items()}
    if not domestic and not result["endpoint"]:
        result["endpoint"] = cdn.get(ini, upload, "account")
    if cdn.get(ini, target, "type") == "static":
        result["link"] = "public"
        result["public_url"] = cdn.get(ini, target, "base_url", result["public_url"])
    result["key_id"] = result["secret"] = ""
    return result


def numeric(value, label, minimum=0, integer=False):
    try:
        number = int(value) if integer else float(value)
        if math.isfinite(number) and number >= minimum:
            return str(number) if integer else value
    except ValueError:
        pass
    raise ValueError(f"{label} 必须为大于或等于 {minimum} 的{'整数' if integer else '数字'}。")


def bandwidth_settings(values, proxy_values):
    total = float(numeric(values["total_mbps"], "总上传带宽", 0))
    reserve = float(numeric(values["reserve_mbps"], "预留带宽", 0))
    if reserve >= total:
        raise ValueError("预留带宽必须小于总上传带宽。")
    return BandwidthSettings(
        mode=BANDWIDTH_MODES[values["mode"]], total_mbps=total, reserve_mbps=reserve,
        fixed_rate_kib=int(numeric(proxy_values["DOWNLOAD_RATE"], "固定限速", 0, True)),
        max_connections=int(numeric(proxy_values["DOWNLOAD_CONNECTIONS"], "最大并发下载数", 1, True)),
        interface_index=int(numeric(values["interface_index"], "网卡索引", 0, True)))


def http_url(value, label):
    parsed = urlsplit(value)
    if parsed.scheme not in ("https", "http") or not parsed.hostname or parsed.username or parsed.password or parsed.query or parsed.fragment:
        raise ValueError(f"{label} 必须是有效的 HTTP(S) 地址。")


def platform_config(values, domestic, required):
    fields = {key: value.strip() for key, value in values.items()}
    fields.setdefault("auto_upload", "true")
    for key, _ in MANUAL_ZIP_FIELDS:
        fields.setdefault(key, "")
    if fields["auto_upload"] not in ("true", "false"):
        raise ValueError("自动上传必须为 true 或 false。")
    if fields["auto_upload"] == "false" and any(fields[key] for key, _ in MANUAL_ZIP_FIELDS):
        for key in ("manual_manifest_hash", "manual_zip_hash"):
            if fields[key] and not re.fullmatch(r"[0-9a-fA-F]{64}", fields[key]):
                raise ValueError("独立 ZIP 的哈希若填写，须为 64 位十六进制。")
            fields[key] = fields[key].upper()
        fields["manual_zip_size"] = numeric(fields["manual_zip_size"], "独立 ZIP 文件大小", 1, True)
        manual_object_name(fields["manual_zip_name"], fields["manual_manifest_hash"], fields["manual_zip_hash"])
    if not domestic and fields["endpoint"]:
        fields["endpoint"] = cdn.r2_endpoint(fields["endpoint"])
    if fields["prefix"]:
        fields["prefix"] = cdn.with_slash(fields["prefix"].lstrip("/"))
    if required:
        needed = ("endpoint", "region", "bucket", "profile") if fields["auto_upload"] == "true" or fields["link"] == "signed" else ("bucket",)
        for key in needed:
            if not fields[key]:
                raise ValueError(f"{'国内' if domestic else '海外'}平台缺少 {key}。")
        if fields["endpoint"]:
            http_url(fields["endpoint"], "S3 端点")
        if fields["link"] == "public":
            http_url(fields["public_url"], "公开下载地址")
    if fields["link"] == "public":
        fields["public_url"] = cdn.with_slash(fields["public_url"])
    for key in ("expires", "expires_jitter", "max_requests"):
        fields[key] = numeric(fields[key], key, 1 if key == "expires" else 0, integer=True)
    if bool(fields["key_id"]) != bool(fields["secret"]):
        raise ValueError("更新密钥时必须同时输入 Access Key ID 和 Secret Access Key。")
    if fields["addressing"] not in ("virtual", "path") or fields["link"] not in ("signed", "public"):
        raise ValueError("无效的 S3 地址格式或下载方式。")
    if int(fields["max_requests"]) and fields["link"] == "signed" and not fields["max_requests_param"]:
        raise ValueError("启用下载次数限制时必须填写限制参数。")
    upload = {key: value for key, value in fields.items() if key not in ("key_id", "secret")}
    if fields["link"] == "public":
        target = {"type": "static", "base_url": fields["public_url"]}
    else:
        target = {"type": "s3", **{key: upload[key] for key in
                  ("endpoint", "region", "bucket", "prefix", "addressing", "expires", "expires_jitter",
                   "max_requests", "max_requests_param", "profile")}}
    return upload, target, fields


def configure(ini, general, domestic, overseas, proxy_settings):
    enabled = general["enabled"] == "true"
    use_r2 = general["overseas"] == "r2"
    cn_upload, cn_target, cn_keys = platform_config(domestic, True, enabled)
    r2_upload, r2_target, r2_keys = platform_config(overseas, False, enabled and use_r2)
    if cn_keys["profile"] == r2_keys["profile"] and (
            cn_keys["key_id"] or r2_keys["key_id"]):
        raise ValueError("同时使用两个平台时，请分别使用独立的 AWS 密钥配置名。")
    for section, specs in (("redirect", GENERAL), ("upload", UPLOAD), ("prepare", PREPARE)):
        if not ini.has_section(section):
            ini.add_section(section)
        for key, label, _ in specs:
            integer = key in ("quota_per_ip", "max_origin_downloads")
            ini[section][key] = numeric(general[key], label, integer=integer)
    for key, label, _ in PROXY[2:]:
        proxy_settings[key] = numeric(proxy_settings[key], label, 1 if key != "DOWNLOAD_RATE" else 0, True)
    ports = [int(proxy_settings[key]) for key in ("PORT", "STATUS_PORT", "ROUTER_PORT")]
    if len(set(ports)) != 3 or max(ports) > 65535:
        raise ValueError("三个端口必须不同，并且在 1–65535 之间。")
    for key in ("NGINX_DIR", "PYTHON"):
        if any(character in proxy_settings[key] for character in '"%\r\n'):
            raise ValueError(f"{key} 路径中不能包含双引号、百分号或换行。")
    ini["redirect"]["enabled"] = general["enabled"]
    ini["redirect"]["listen"] = f'127.0.0.1:{proxy_settings["ROUTER_PORT"]}'
    ini["upload"]["overseas"] = general["overseas"]
    ini["prepare"]["transfer_mode"] = "structured"
    ini["ip_ranges"] = {"source": general["source"]}
    ini["upload.cn"], ini["upload.r2"] = cn_upload, r2_upload
    ini["target.cn"] = cn_target
    ini["target.default"] = r2_target if use_r2 else cn_target
    return cn_keys, r2_keys


def write_ini(path, ini):
    path.parent.mkdir(parents=True, exist_ok=True)
    temp = path.with_name(path.name + ".tmp")
    with temp.open("w", encoding="utf-8") as stream:
        ini.write(stream)
    temp.replace(path)


def load_credentials():
    result = configparser.ConfigParser(interpolation=None)
    result.read(cdn.credentials_file(), encoding="utf-8")
    return result


def update_credentials(platforms):
    credentials = load_credentials()
    changed = False
    for fields in platforms:
        if fields["key_id"]:
            profile = fields["profile"]
            if not profile:
                raise ValueError("保存密钥需要 AWS 配置名。")
            if not credentials.has_section(profile):
                credentials.add_section(profile)
            credentials[profile]["aws_access_key_id"] = fields["key_id"]
            credentials[profile]["aws_secret_access_key"] = fields["secret"]
            changed = True
    if changed:
        write_ini(cdn.credentials_file(), credentials)


class Manager:
    def __init__(self, root):
        self.root = root
        self.process = None
        self.busy = False
        root.title("CMU 下载分流管理")
        root.geometry("860x780")
        root.minsize(740, 660)
        root.columnconfigure(0, weight=1)
        root.rowconfigure(1, weight=1)
        ttk.Label(root, text="CMU 下载分流管理", font=("Microsoft YaHei UI", 18, "bold")).grid(
            row=0, column=0, sticky="w", padx=16, pady=(14, 8))
        tabs = ttk.Notebook(root)
        tabs.grid(row=1, column=0, sticky="nsew", padx=16, pady=(0, 8))
        ini = cdn.read_ini(cdn.INI)
        saved = proxy.read_saved()
        rules = self.tab(tabs, "分流规则")
        self.general = {}
        self.field(rules, self.general, "enabled", "CDN 分流", cdn.get(ini, "redirect", "enabled", "false"),
                   ("true", "false"))
        for section, specs in (("redirect", GENERAL), ("upload", UPLOAD), ("prepare", PREPARE)):
            for key, label, default in specs:
                self.field(rules, self.general, key, label, cdn.get(ini, section, key, default))
        self.field(rules, self.general, "source", "大陆 IP 数据源",
                   cdn.get(ini, "ip_ranges", "source", "https://ftp.apnic.net/stats/apnic/delegated-apnic-latest"))
        self.field(rules, self.general, "overseas", "海外平台 (r2 / 同国内 bitiful)",
                   cdn.get(ini, "upload", "overseas", "r2"), ("r2", "bitiful"))
        routing = self.tab(tabs, "临时下载路线")
        policy = DownloadPolicy.load(ini["redirect"]) if ini.has_section("redirect") else DownloadPolicy(
            "auto", "enabled", "enabled", "资源下载暂时不可用，请稍后重新连接服务器。")
        self.route_vars = {}
        self.field(routing, self.route_vars, "route_mode", "全服下载路线",
                   choice_label(ROUTE_MODES, policy.mode), tuple(ROUTE_MODES))
        self.field(routing, self.route_vars, "cn_route", "国内 CDN",
                   choice_label(CDN_ACTIONS, policy.cn), tuple(CDN_ACTIONS))
        self.field(routing, self.route_vars, "default_route", "海外 CDN",
                   choice_label(CDN_ACTIONS, policy.default), tuple(CDN_ACTIONS))
        self.field(routing, self.route_vars, "pause_message", "暂停下载提示", policy.pause_message)
        ttk.Button(routing, text="立即应用下载路线", command=self.save_policy).grid(
            row=4, column=1, sticky="w", pady=(12, 4))
        ttk.Button(routing, text="清除 IP 分流记录（测试用）", command=self.clear_routes).grid(
            row=5, column=1, sticky="w", pady=(4, 12))
        ttk.Label(routing, text="自动模式保留小体积增量下载。强制 CDN 模式下，所有缺失资源均走指定路线，"
                   "首次下载仍需重连。选择暂停时，已有完整缓存的玩家可以正常进入。"
                   "\n如果两个 CDN 都被禁用并互相转发，将暂停需要 CDN 的下载。"
                   "\n如果海外平台设为同国内，海外路线将遵循国内 CDN 的状态。",
                   wraplength=690, justify="left").grid(row=6, column=0, columnspan=2, sticky="w", pady=8)
        self.domestic = self.platform_tab(tabs, "国内平台", platform_values(ini, True))
        self.overseas = self.platform_tab(tabs, "海外平台", platform_values(ini, False))
        manual = self.tab(tabs, "独立资源包")
        ttk.Label(manual, text="手动 ZIP 可仅填写对象文件名和字节数。"
                  "未填写资源清单哈希时，每次游戏版本变化后请重新检查已上传资源。",
                  wraplength=690, justify="left").grid(row=0, column=0, columnspan=2, sticky="w", pady=(0, 6))
        for title, fields, values in (("国内平台", self.domestic, platform_values(ini, True)),
                                      ("海外平台", self.overseas, platform_values(ini, False))):
            ttk.Label(manual, text=title, font=("Microsoft YaHei UI", 11, "bold")).grid(
                row=manual.grid_size()[1], column=0, sticky="w", pady=(8, 4))
            for key, label in MANUAL_ZIP_FIELDS:
                self.field(manual, fields, key, label, values[key])
            ttk.Button(manual, text="导入独立 ZIP 校验信息", command=lambda f=fields: self.import_descriptor(f)).grid(
                row=manual.grid_size()[1], column=1, sticky="w", pady=(4, 12))
        panel = self.tab(tabs, "代理设置")
        self.proxy_vars = {}
        for key, label, default in PROXY[:5]:
            self.field(panel, self.proxy_vars, key, label, saved.get(key, default),
                       browse=key == "NGINX_DIR")
        self.field(panel, self.proxy_vars, "CDN", "启动代理时运行 CDN 服务", saved.get("CDN", "y"), ("y", "n"))
        bandwidth_panel = self.tab(tabs, "带宽控制")
        try:
            bandwidth = BandwidthSettings.load(SETTINGS_PATH, BandwidthSettings(
                fixed_rate_kib=int(saved.get("DOWNLOAD_RATE", "512")),
                max_connections=int(saved.get("DOWNLOAD_CONNECTIONS", "4"))))
        except (OSError, ValueError, TypeError):
            bandwidth = BandwidthSettings()
        self.bandwidth_vars = {}
        self.field(bandwidth_panel, self.bandwidth_vars, "mode", "限速方式",
                   choice_label(BANDWIDTH_MODES, bandwidth.mode), tuple(BANDWIDTH_MODES))
        self.field(bandwidth_panel, self.proxy_vars, "DOWNLOAD_RATE",
                   "固定单连接限速 (KiB/s，0 = 不限)", str(bandwidth.fixed_rate_kib))
        self.field(bandwidth_panel, self.bandwidth_vars, "total_mbps",
                   "总上传带宽 (Mbps)", str(bandwidth.total_mbps))
        self.field(bandwidth_panel, self.bandwidth_vars, "reserve_mbps",
                   "预留带宽 (Mbps)", str(bandwidth.reserve_mbps))
        self.field(bandwidth_panel, self.proxy_vars, "DOWNLOAD_CONNECTIONS",
                   "最大并发下载数", str(bandwidth.max_connections))
        self.field(bandwidth_panel, self.bandwidth_vars, "interface_index",
                   "监测网卡索引 (0 = 自动)", str(bandwidth.interface_index))
        ttk.Button(bandwidth_panel, text="立即应用带宽设置", command=self.save_bandwidth).grid(
            row=6, column=1, sticky="w", pady=12)
        ttk.Label(bandwidth_panel, text="动态模式每秒采样网卡出站流量，扣除当前资源下载流量，"
                  "将剩余可用带宽分给下载连接。降低最大连接数后，现有连接可继续传输，新的连接等待名额。"
                  "\n网卡自动选择默认 IPv4 出口。如果使用特殊隧道，可填写 Windows 网卡的接口索引。",
                  wraplength=690, justify="left").grid(row=7, column=0, columnspan=2, sticky="w", pady=8)
        self.bandwidth_live = tk.StringVar(value="等待下载代理启动……")
        ttk.Label(bandwidth_panel, textvariable=self.bandwidth_live, wraplength=690, justify="left",
                  font=("Microsoft YaHei UI", 10)).grid(row=8, column=0, columnspan=2, sticky="w", pady=14)
        panel = self.tab(tabs, "运行日志")
        self.tabs = tabs
        self.log_panel = panel
        panel.columnconfigure(0, weight=1)
        self.log_name = tk.StringVar(value="cdn_redirect.log")
        log_bar = ttk.Frame(panel)
        log_bar.grid(row=0, column=0, columnspan=3, sticky="ew", pady=(0, 8))
        ttk.Combobox(log_bar, textvariable=self.log_name, state="readonly",
                     values=("cdn_redirect.log", "cdn_prepare.log", "cn_ip_update.log")).pack(side="left")
        self.follow_log = tk.BooleanVar(value=True)
        ttk.Checkbutton(log_bar, text="自动跟随最新日志", variable=self.follow_log).pack(side="left", padx=12)
        ttk.Button(log_bar, text="打开日志文件", command=self.open_log).pack(side="right")
        self.log = tk.Text(panel, height=20, wrap="word", state="disabled")
        self.log.grid(row=1, column=0, columnspan=2, sticky="nsew")
        scrollbar = ttk.Scrollbar(panel, command=self.log.yview)
        scrollbar.grid(row=1, column=2, sticky="ns")
        self.log.configure(yscrollcommand=scrollbar.set)
        panel.rowconfigure(1, weight=1)
        self.last_log = None
        self.status_prefix = ""
        self.build_catalog = BuildCatalog(HERE / "cdn_build.json")
        bar = ttk.Frame(root)
        bar.grid(row=2, column=0, sticky="ew", padx=16, pady=8)
        for label, command in (("保存并应用", self.save), ("测试平台", self.test), ("重新发布资源", self.publish),
                               ("检查已上传资源", self.verify_uploads),
                               ("刷新地区 IP", self.refresh_ip)):
            ttk.Button(bar, text=label, command=command).pack(side="left", padx=(0, 8))
        self.status = tk.StringVar()
        ttk.Label(root, textvariable=self.status, wraplength=810).grid(row=3, column=0, sticky="w", padx=16, pady=(0, 12))
        self.update_status()
        self.tick()

    def tab(self, tabs, title):
        frame = ttk.Frame(tabs, padding=14)
        tabs.add(frame, text=title)
        frame.columnconfigure(1, weight=1)
        return frame

    def field(self, parent, fields, key, label, value, choices=None, browse=False):
        row = parent.grid_size()[1]
        ttk.Label(parent, text=label).grid(row=row, column=0, sticky="w", padx=(0, 12), pady=4)
        variable = fields[key] = tk.StringVar(value=value)
        if choices:
            widget = ttk.Combobox(parent, textvariable=variable, values=choices, state="readonly")
        else:
            widget = ttk.Entry(parent, textvariable=variable, show="*" if key == "secret" else "")
        widget.grid(row=row, column=1, sticky="ew", pady=4)
        if browse:
            ttk.Button(parent, text="浏览", command=lambda: self.choose_folder(variable)).grid(row=row, column=2, padx=4)

    @staticmethod
    def choose_folder(variable):
        folder = filedialog.askdirectory()
        if folder:
            variable.set(folder)

    def platform_tab(self, tabs, title, values):
        frame = self.tab(tabs, title)
        fields = {}
        for key, label in PLATFORM:
            choices = {"addressing": ("virtual", "path"), "link": ("signed", "public"),
                       "auto_upload": ("true", "false")}.get(key)
            self.field(frame, fields, key, label, values[key], choices)
        ttk.Label(frame, text="密钥留空则继续使用已保存的 AWS 配置。\n"
                  "独立打包的 ZIP 可导入校验信息；留空时使用服务器生成的 ZIP。").grid(
            row=frame.grid_size()[1], column=1, sticky="w", pady=8)
        return fields

    def import_descriptor(self, fields):
        path = filedialog.askopenfilename(filetypes=[("ZIP 校验 JSON", "*.json")])
        if not path:
            return
        try:
            info = json.loads(Path(path).read_text(encoding="utf-8"))
            for key in ("manual_manifest_hash", "manual_zip_hash"):
                if not re.fullmatch(r"[0-9a-fA-F]{64}", info[key]):
                    raise ValueError("校验文件的哈希格式无效。")
            size = numeric(str(info["manual_zip_size"]), "独立 ZIP 文件大小", 1, True)
            name = manual_object_name(info.get("manual_zip_name", info.get("object_name", "")),
                                      info["manual_manifest_hash"], info["manual_zip_hash"])
            fields["manual_manifest_hash"].set(info["manual_manifest_hash"].upper())
            fields["manual_zip_hash"].set(info["manual_zip_hash"].upper())
            fields["manual_zip_size"].set(size)
            fields["manual_zip_name"].set(name)
            fields["auto_upload"].set("false")
        except (OSError, ValueError, TypeError, KeyError) as error:
            messagebox.showerror("无法导入校验信息", str(error), parent=self.root)

    @staticmethod
    def values(fields):
        return {key: var.get().strip() for key, var in fields.items()}

    def collect(self):
        ini = cdn.read_ini(cdn.INI)
        general = self.values(self.general)
        saved = {**proxy.read_saved(), **self.values(self.proxy_vars)}
        platforms = configure(ini, general, self.values(self.domestic), self.values(self.overseas), saved)
        apply_policy(ini, self.values(self.route_vars))
        return ini, saved, platforms

    def get_bandwidth(self):
        return bandwidth_settings(self.values(self.bandwidth_vars), self.values(self.proxy_vars))

    def save_bandwidth(self):
        try:
            settings = self.get_bandwidth()
            saved = proxy.read_saved()
            saved.update(DOWNLOAD_RATE=str(settings.fixed_rate_kib), DOWNLOAD_CONNECTIONS=str(settings.max_connections))
            proxy.write_saved(saved)
            settings.save(SETTINGS_PATH)
            self.update_status("已保存带宽设置；运行中的新版下载代理会自动读取。")
        except (OSError, ValueError, TypeError, SystemExit) as error:
            messagebox.showerror("带宽设置保存失败", str(error), parent=self.root)

    def update_bandwidth_status(self):
        try:
            data = json.loads(STATUS_PATH.read_text(encoding="utf-8"))
            if time.time() - data["timestamp"] > 5:
                raise ValueError("Inactive proxy")
            fmt = lambda value: f"{value:.2f} Mbps" if value is not None else "待采样"
            mode = choice_label(BANDWIDTH_MODES, data["mode"])
            budget = "不限速" if data.get("fixed_unlimited") else fmt(data["budget_mbps"])
            self.bandwidth_live.set(
                f"{mode} · 网卡 {data['interface_index'] or '未检测到'} · 下载连接 {data['active']}/{data['max_connections']}"
                f"\n总出站 {fmt(data['total_mbps'])}    其他流量（含游戏）{fmt(data['other_mbps'])}"
                f"\n资源下载 {fmt(data['download_mbps'])}    当前下载带宽预算 {budget}"
                + (f"\n监测错误：{data['error']}" if data.get("error") else ""))
        except (OSError, ValueError, TypeError, KeyError):
            self.bandwidth_live.set("下载代理未运行或尚未收到实时数据。")

    def save_policy(self):
        try:
            ini = cdn.read_ini(cdn.INI)
            if not ini.has_section("redirect"):
                self.general["enabled"].set("true")
                self.save()
                return
            apply_policy(ini, self.values(self.route_vars))
            ini["redirect"]["enabled"] = "true"
            write_ini(cdn.INI, ini)
            self.general["enabled"].set("true")
            self.update_status("已即时应用下载路线。")
        except (OSError, ValueError, configparser.Error) as error:
            messagebox.showerror("应用失败", str(error), parent=self.root)

    def clear_routes(self):
        # The records live in the running router, so ask it directly; http.client ignores any system HTTP proxy.
        port = int(proxy.read_saved().get("ROUTER_PORT", "1219"))

        def worker():
            connection = http.client.HTTPConnection("127.0.0.1", port, timeout=5)
            try:
                connection.request("POST", CLEAR_ROUTES_PATH, headers={"X-CMU-Admin": "1", "Content-Length": "0"})
                response = connection.getresponse()
                body = response.read()
                if response.status == 404:
                    result = "清除失败：运行中的分流服务是旧版，请重启下载代理。"
                elif response.status != 200:
                    result = f"清除失败：分流服务返回 HTTP {response.status}。"
                else:
                    result = f"已清除 {json.loads(body)['cleared']} 条 IP 分流记录。"
            except (OSError, http.client.HTTPException, ValueError, KeyError):
                result = f"清除失败：连不上分流服务 (127.0.0.1:{port})，请确认下载代理已启动。"
            finally:
                connection.close()
            self.root.after(0, lambda: self.update_status(result))

        threading.Thread(target=worker, daemon=True).start()

    def save(self):
        try:
            bandwidth = self.get_bandwidth()
            ini, saved, platforms = self.collect()
            update_credentials(platforms)
            proxy.write_saved(saved)
            bandwidth.save(SETTINGS_PATH)
            write_ini(cdn.INI, ini)
            for fields in (self.domestic, self.overseas):
                fields["key_id"].set("")
                fields["secret"].set("")
            self.update_status("已保存。带宽设置即时生效，代理端口在下次启动时生效。")
            return True
        except (OSError, ValueError, configparser.Error, SystemExit) as error:
            messagebox.showerror("保存失败", str(error), parent=self.root)
            return False

    def update_status(self, prefix=""):
        self.status_prefix = prefix
        try:
            ini = cdn.read_ini(cdn.INI)
            if not ini.getboolean("redirect", "enabled", fallback=False):
                state = "CDN 分流已关闭。"
            else:
                policy = DownloadPolicy.load(ini["redirect"])
                labels = {"cn": "国内 CDN", "default": "海外 CDN", "origin": "游戏服务器", "blocked": "暂停"}
                route = f"国内 → {labels[policy.resolve(True, ini)]}；海外 → {labels[policy.resolve(False, ini)]}。"
                build = self.build_catalog.get()
                ready = [labels[name] for name in ("cn", "default") if build.verified_zip(ini, name) is not None
                         ] if build is not None and build.target_signature == target_signature(ini) else []
                state = route + (f" 已发布：{'、'.join(ready)}。" if ready else " 等待 CDN 资源发布。")
        except (OSError, ValueError, TypeError, KeyError, configparser.Error):
            state = "等待当前目标的资源发布。"
        self.status.set((prefix + "  " + state).strip())

    def test(self):
        if self.busy:
            return
        try:
            _, _, platforms = self.collect()
            credentials = load_credentials()
        except (OSError, ValueError, configparser.Error) as error:
            messagebox.showerror("配置错误", str(error), parent=self.root)
            return
        selected = platforms if self.general["overseas"].get() == "r2" else platforms[:1]
        self.busy = True
        self.status.set("正在测试平台的读取权限……")

        def worker():
            results = []
            for label, fields in zip(("国内", "海外"), selected):
                try:
                    if fields["auto_upload"] == "false" and fields["link"] == "public":
                        results.append(f"{label}: 手动上传、公开下载地址，请用「检查已上传资源」验证实际 ZIP。")
                        continue
                    profile = credentials[fields["profile"]] if credentials.has_section(fields["profile"]) else {}
                    key = fields["key_id"] or profile.get("aws_access_key_id", "")
                    secret = fields["secret"] or profile.get("aws_secret_access_key", "")
                    if not key or not secret:
                        raise ValueError("缺少密钥")
                    with contextlib.redirect_stdout(io.StringIO()) as output:
                        cdn.check_keys(label, fields["endpoint"], fields["region"], fields["bucket"],
                                       fields["prefix"], key, secret, fields["addressing"] == "virtual")
                    results.append(output.getvalue().strip())
                except Exception as error:
                    results.append(f"{label}: {type(error).__name__}（检查配置与密钥）")
            self.root.after(0, lambda: self.test_done("\n".join(results)))

        threading.Thread(target=worker, daemon=True).start()

    def test_done(self, result):
        self.busy = False
        self.update_status()
        messagebox.showinfo("平台读取权限测试", result, parent=self.root)

    def launch(self, script, arguments, logfile):
        if self.process is not None:
            messagebox.showinfo("正在运行", "请等待当前任务结束。", parent=self.root)
            return
        if not self.save():
            return
        try:
            with (HERE / logfile).open("ab") as output:
                self.process = subprocess.Popen([sys.executable, "-u", str(HERE / script), *arguments],
                                                stdout=output, stderr=subprocess.STDOUT, cwd=HERE,
                                                creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
            self.log_name.set(logfile)
            self.tabs.select(self.log_panel)
            self.status.set("后台任务运行中，进度可在运行日志页查看。")
        except OSError as error:
            messagebox.showerror("无法启动任务", str(error), parent=self.root)

    def publish(self):
        if self.general["enabled"].get() != "true":
            messagebox.showinfo("CDN 分流", "请先启用 CDN 分流。", parent=self.root)
            return
        self.launch("prepare_cdn_first_download.py",
                    ["--server", f'http://127.0.0.1:{self.proxy_vars["STATUS_PORT"].get()}', "--no-delete", "--republish"],
                    "cdn_prepare.log")

    def verify_uploads(self):
        self.launch("prepare_cdn_first_download.py",
                    ["--server", f'http://127.0.0.1:{self.proxy_vars["STATUS_PORT"].get()}',
                     "--verify-only", "--no-delete"], "cdn_prepare.log")

    def refresh_ip(self):
        # Reload the already-rendered configuration if the previous proxy is still running.
        previous = proxy.read_saved()
        nginx = Path(previous.get("NGINX_DIR", "")) / "nginx.exe"
        config = proxy.LOCAL_NGINX if proxy.LOCAL_NGINX.exists() else HERE / "nginx.conf"
        arguments = []
        if nginx.is_file() and (nginx.parent / "logs" / "nginx.pid").is_file():
            arguments = ["--nginx-exe", str(nginx.resolve()), "--nginx-conf", str(config)]
        self.launch("update_cn_ip_ranges.py", arguments, "cn_ip_update.log")

    def tick(self):
        self.update_bandwidth_status()
        if self.process is not None and self.process.poll() is not None:
            code = self.process.returncode
            self.process = None
            self.update_status("后台任务结束。" if code == 0 else f"后台任务失败 (退出码 {code})，请查看日志。")
        elif self.process is None and not self.busy:
            self.update_status(self.status_prefix)
        path = HERE / self.log_name.get()
        try:
            with path.open("rb") as stream:
                stream.seek(max(0, path.stat().st_size - 65536))
                content = stream.read().decode("utf-8", errors="replace")
        except OSError:
            content = "暂无日志。"
        if content != self.last_log:
            position = self.log.yview()[0]
            self.last_log = content
            self.log.configure(state="normal")
            self.log.delete("1.0", "end")
            self.log.insert("end", content)
            if self.follow_log.get():
                self.log.see("end")
            else:
                self.log.yview_moveto(position)
            self.log.configure(state="disabled")
        self.root.after(1500, self.tick)

    def open_log(self):
        path = HERE / self.log_name.get()
        if path.is_file():
            os.startfile(path)
        else:
            messagebox.showinfo("日志", "暂无日志文件。", parent=self.root)


if __name__ == "__main__":
    root = tk.Tk()
    Manager(root)
    root.mainloop()
