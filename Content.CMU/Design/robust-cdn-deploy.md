# Robust.Cdn 部署说明

Robust.Cdn 负责两件事：保存每次发布的客户端和服务端构建，并给玩家提供**增量下载**（只下载变化的文件）。游戏服务器通过 SS14.Watchdog 从它拉取新版本，保证服务器运行的版本和玩家下载的客户端一致。

参考：官方文档 [Setting up Robust.Cdn](https://docs.spacestation14.com/en/server-hosting/setting-up-robust-cdn.html)。

## 0. 仓库已经准备好的部分

- `.github/workflows/publish.yml`：手动触发的「Publish」工作流，编译客户端、Windows 服务端、Linux 服务端，再上传到 Robust.Cdn。
- `Tools/publish_multi_request.py`：上传脚本。CDN 地址读取 GitHub 仓库变量 `ROBUST_CDN_URL`，不设置时保持上游 CMU 的地址；fork ID 固定为 `cmu`。
- `update_and_run_server.bat`：当前的手动更新脚本。改用 Watchdog 后不再需要它。

## 1. 准备一台服务器

- 推荐 Linux，安装 Docker 和 Docker Compose。
- 一个域名（下文用 `cdn.example.com` 代替），解析到这台服务器。
- **国内服务器对外提供 HTTP(S) 需要域名 ICP 备案**，否则云厂商一般会拦截 80/443 端口。
- 带宽：首次下载约 1 GB/人，之后每次更新几十 MB/人。增量下载接口是 POST，前置 CDN 无法缓存，流量走这台服务器。
- **不要用 Cloudflare 代理它**（官方文档：违反其服务条款，大文件会被限速）。

## 2. 运行 Robust.Cdn（Docker）

目录结构：

```
robust-cdn/
├── docker-compose.yml
├── appsettings.json
├── builds/
├── manifest/
└── database/
```

`docker-compose.yml`（官方示例）：

```yaml
services:
  robust_cdn:
    image: ghcr.io/space-wizards/robust.cdn:2
    container_name: robust_cdn
    user: 1654:1654
    volumes:
      - ./appsettings.json:/app/appsettings.json
      - ./builds:/builds
      - ./manifest:/manifest
      - ./database:/database
    ports:
      - 8080:8080
    restart: unless-stopped
```

三个数据目录要让容器用户能写：`sudo chown -R 1654:1654 builds manifest database`。

`appsettings.json`（按官方示例改为本 fork；尖括号里的值自己填）：

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning",
      "Robust": "Information"
    }
  },
  "Manifest": {
    "FileDiskPath": "/builds",
    "DatabaseFileName": "/manifest/manifest.db",
    "Forks": {
      "cmu": {
        "UpdateToken": "<一串足够长的随机字符串，同时填到 GitHub 的 PUBLISH_TOKEN>",
        "NotifyWatchdogs": [
          {
            "WatchdogUrl": "http://<游戏服务器上 Watchdog 的地址>:5000/",
            "Instance": "<Watchdog 里的实例名>",
            "ApiToken": "<Watchdog 实例的 ApiToken>"
          }
        ],
        "Private": false,
        "PruneBuildsDays": 30,
        "DisplayName": "CMU CN"
      }
    }
  },
  "Cdn": {
    "DatabaseFileName": "/database/content.db",
    "StreamCompressLevel": 5,
    "DefaultFork": "cmu"
  },
  "BaseUrl": "https://cdn.example.com/",
  "PathBase": "/",
  "AllowedHosts": "*"
}
```

- 容器内默认监听 8080，与 compose 的端口映射对应；官方示例里的 `Urls`（`http://localhost:27690/`）是非 Docker 部署才用的，这里不写。
- `PruneBuildsDays`：旧构建保留天数，按磁盘大小调整。
- 暂时没有 Watchdog 的话，可以先删掉 `NotifyWatchdogs`。

启动：`docker compose up -d`，然后 `docker logs -f robust_cdn` 看是否正常。

## 3. 反向代理与 HTTPS

用 Caddy 最省事（自动申请证书）。`Caddyfile`（官方示例套上域名）：

```
cdn.example.com {
    request_body {
        max_size 512MB
    }

    reverse_proxy localhost:8080 {
        flush_interval -1
    }

    encode zstd gzip {
        match header Content-Type application/json*
    }
}
```

用 Nginx 的话，`location /` 里至少要有：`client_max_body_size 512m;`、`proxy_request_buffering off;`、`proxy_buffering off;`、`proxy_read_timeout 120s;`，再 `proxy_pass http://localhost:8080;`。证书另行配置。

## 4. GitHub 仓库设置

在 GitHub 仓库 **Settings → Secrets and variables → Actions** 里：

| 类型 | 名称 | 值 |
|---|---|---|
| Variable | `ROBUST_CDN_URL` | `https://cdn.example.com/` |
| Secret | `PUBLISH_TOKEN` | 与 `appsettings.json` 里的 `UpdateToken` 相同 |

发布：**Actions → Publish → Run workflow**。

- 第一次可以先勾选 `dry_run`，只编译验证、不上传。
- 没有私有音频仓库的访问令牌（`AUDIO_REPO_TOKEN`）时，勾选 `skip_private_audio`，用公开的占位音频。
- 成功后访问 `https://cdn.example.com/fork/cmu/manifest`，应该能看到刚发布的版本。

## 5. 游戏服务器改用 SS14.Watchdog

Watchdog 负责从 CDN 下载对应版本的服务端、启动和自动更新。参考 [SS14.Watchdog](https://github.com/space-wizards/SS14.Watchdog/)。实例配置里的更新部分：

```yaml
UpdateType: "Manifest"
Updates:
  ManifestUrl: "https://cdn.example.com/fork/cmu/manifest"
```

- 服务器参数（端口、`console.loginlocal=false`、模式锁定等）写进 Watchdog 实例目录下的 `config.toml`。
- 配好第 2 步里的 `NotifyWatchdogs` 后，每次发布完成，CDN 会通知 Watchdog 更新。
- 玩家的下载地址由 Watchdog 根据清单自动传给服务器，不需要手动设置 `build.download_url` 之类的参数。

## 6. 发布流程（部署完成后）

1. 代码推送到 GitHub。
2. 手动运行「Publish」工作流。
3. 工作流编译、上传到 Robust.Cdn。
4. Robust.Cdn 通知 Watchdog，游戏服务器在合适的时机更新重启。
5. 玩家连接时只下载变化的文件。

## 待确认

- CDN 服务器放在哪里（和游戏服务器同机，还是另一台国内 VPS），以及带宽和计费方式。
- 域名和备案。
- 是否有 `AUDIO_REPO_TOKEN`；没有的话发布版会使用占位音频。
