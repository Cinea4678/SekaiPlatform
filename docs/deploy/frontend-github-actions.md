# 前端 GitHub Actions 自动部署操作手册

## 目标

`Web Deploy` workflow 负责构建 `web/` 前端，并把 `web/dist` 发布到生产服务器 nginx 静态目录。

触发规则：

- PR 修改 `web/**`、`.github/workflows/web.yml`、`deploy/deploy-web-static` 或本文档时，只执行构建、lint 和打包校验。
- `main` 分支修改上述路径时，构建成功后自动部署到 production environment。
- 也可以从 GitHub Actions 页面手动触发 `Web Deploy`，用于重发当前 `main` 前端产物。

## 服务器脚本

服务器需要安装仓库内脚本：

```bash
scp deploy/deploy-web-static <deploy-user>@<server-host>:/tmp/deploy-web-static
ssh <deploy-user>@<server-host> \
  'sudo install -m 0755 /tmp/deploy-web-static /usr/local/bin/deploy-web-static'
```

默认静态目录为：

```text
/opt/sekai-platform-web/current
```

脚本会把前端产物解包到同级 release 目录，并把静态目录切换为指向最新 release 的 symlink。生产环境 nginx 的 `root` 应指向这个静态目录，目录父级需要由部署用户可写。首次执行时，如果静态目录已经是普通目录，会先移动到 `current-backups/` 作为备份。

本地验证脚本语法：

```bash
bash -n deploy/deploy-web-static
```

服务器验证脚本可执行：

```bash
/usr/local/bin/deploy-web-static --help
```

## GitHub production environment

复用后端部署已有的 production environment 配置：

| 类型 | Name | 说明 |
|---|---|---|
| Secret | `SEKAI_DEPLOY_HOST` | 生产服务器地址 |
| Secret | `SEKAI_DEPLOY_SSH_KEY` | 部署 SSH 私钥 |
| Secret | `SEKAI_DEPLOY_KNOWN_HOSTS` | 服务器 known_hosts |
| Variable | `SEKAI_DEPLOY_USER` | SSH 用户 |
| Variable | `SEKAI_DEPLOY_PORT` | SSH 端口，默认 `22` |

前端部署可选变量：

| 类型 | Name | 默认值 |
|---|---|---|
| Variable | `SEKAI_WEB_DEPLOY_SCRIPT` | `/usr/local/bin/deploy-web-static` |
| Variable | `SEKAI_WEB_ROOT` | `/opt/sekai-platform-web/current` |

## 手动部署验证

在本地构建并打包：

```bash
cd web
pnpm install --frozen-lockfile
pnpm lint
pnpm build
cd ..
tar --no-xattrs -czf /tmp/sekai-platform-web.tar.gz -C web/dist .
```

上传到服务器并干跑：

```bash
scp /tmp/sekai-platform-web.tar.gz <deploy-user>@<server-host>:/tmp/sekai-platform-web.tar.gz
ssh <deploy-user>@<server-host> \
  '/usr/local/bin/deploy-web-static --artifact /tmp/sekai-platform-web.tar.gz --dry-run'
```

正式发布：

```bash
ssh <deploy-user>@<server-host> \
  '/usr/local/bin/deploy-web-static --artifact /tmp/sekai-platform-web.tar.gz'
```

验证入口：

```bash
curl -fsS http://127.0.0.1/ >/dev/null
curl -fsS http://127.0.0.1/assets/ >/dev/null || true
```
