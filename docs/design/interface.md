# 接口概览

## 文档定位

正式 API 文档维护在 Apifox。

- 平台业务 API Apifox 项目编号：`8210187`
- 开放 API Apifox 项目编号：`8216122`
- 文档站：<https://sekai-platform.apifox.cn/>

当前仓库只保留接口语义概览，不维护本地 OpenAPI 源文件。

开放 API 使用独立 OpenApiService 和独立 Apifox 项目，草案见 `open-api.md`。

## 全局约定

API Base URL：

```text
http://localhost:8080
```

统一约定：

- 外部 API 使用 `/api` 前缀。
- 开放 API 由 OpenApiService 在独立端口承载，当前暂不开放业务接口；后续开放时在该端口下继续使用 `/api` 风格路径。
- 正常响应直接返回 JSON 结果，不额外包裹。
- 错误响应返回 `{ "msg": "...", "trace_id": "..." }`。
- 字段使用 snake_case。
- 外部用户 token 支持 `SEKAI_PLATFORM_AUTH` Cookie 和 `Authorization: Bearer <token>`。
- 业务接口使用登录态中的当前租户。
- 当前租户为空时拒绝访问业务接口。
- 内部 `/internal/...` endpoint 不作为前端公开 API。

## 外部 API

| 模块 | 方法 | 路径 | 说明 |
|---|---|---|---|
| Auth | POST | `/api/auth/login` | 用户名密码登录 |
| Auth | POST | `/api/auth/logout` | 登出 |
| Auth | GET | `/api/auth/session` | 当前登录状态 |
| Auth | GET | `/api/auth/tenants` | 当前用户可访问租户 |
| Auth | PUT | `/api/auth/current-tenant` | 选择或切换当前租户 |
| Users | POST | `/api/users/invitations` | 邀请用户加入当前租户 |
| Assets | GET | `/api/story-types` | 剧情类型 |
| Assets | GET | `/api/story-groups` | 剧情集列表 |
| Assets | GET | `/api/story-groups/{storyGroupId}` | 剧情集详情 |
| Assets | GET | `/api/stories` | 剧情列表 |
| Assets | GET | `/api/stories/{storyId}` | 剧情详情 |
| Assets | GET | `/api/stories/{storyId}/source-lines` | 原文行 |
| Assets | GET | `/api/stories/{storyId}/translation-versions` | 当前租户翻译版本列表 |
| Assets | GET | `/api/translation-versions/{translationVersionId}` | 翻译版本详情 |
| Assets | GET | `/api/translation-versions/{translationVersionId}/lines` | 翻译行 |
| Search | GET | `/api/search` | 搜索原文和当前租户译文 |
| Search | POST | `/api/search/index/rebuild` | 异步触发搜索索引重建 |
| Sync | POST | `/api/sync/jobs` | 手动触发外部数据源同步 |
| Sync | GET | `/api/sync/jobs` | 同步任务列表 |
| Sync | GET | `/api/sync/jobs/{syncJobId}` | 同步任务详情 |
| Import | POST | `/api/import/translation-versions` | 批量导入历史译文 |
| Claiming | GET | `/api/claiming/server-time` | 读取服务器时间 |
| Claiming | GET | `/api/claiming/tasks` | 抢活任务列表 |
| Claiming | GET | `/api/claiming/tasks/{claimTaskId}` | 抢活任务详情 |
| Claiming | POST | `/api/claiming/tasks/{claimTaskId}/claim` | 按志愿顺序抢活任务职能名额 |
| Claiming | GET | `/api/claiming/my-assignments` | 当前用户抢活结果 |
| Claiming | GET | `/api/claiming/attempts` | 同租户所有任务抢活尝试记录 |
| Claiming | GET | `/api/claiming/captcha/config` | 阿里云验证码客户端配置 |
| Claiming Admin | POST | `/api/claiming/admin/tasks` | 创建抢活任务 |
| Claiming Admin | PATCH | `/api/claiming/admin/tasks/{claimTaskId}` | 更新抢活任务 |
| Claiming Admin | POST | `/api/claiming/admin/tasks/{claimTaskId}/publish` | 发布抢活任务 |
| Claiming Admin | POST | `/api/claiming/admin/tasks/{claimTaskId}/cancel` | 取消抢活任务 |
| Claiming Admin | GET | `/api/claiming/admin/attempts` | 管理员抢活审计日志 |

## 对象

| 对象 | 说明 |
|---|---|
| `Tenant` | 租户 |
| `UserProfile` | 用户对外可见信息 |
| `TenantMembership` | 租户成员关系 |
| `StoryGroup` | 剧情集 |
| `Story` | 剧情 |
| `StorySourceLine` | 原文行 |
| `TranslationVersion` | 当前租户翻译版本，包含 `metadata.staff` |
| `TranslationLine` | 当前租户翻译行 |
| `SearchHit` | 行级搜索命中 |
| `SyncJob` | 同步任务 |
| `ClaimTask` | 抢活任务 |
| `ClaimTaskRole` | 抢活任务职能名额 |
| `ClaimAssignment` | 任务抢活结果 |
| `ClaimAttempt` | 抢活尝试日志 |
| `ClaimAttemptChoice` | 抢活职能志愿项 |

## 登录和租户

登录输入：

- `username`：QQ 号。
- `password`：登录密码。

登录响应包含：

- `access_token`
- `expires_at`
- `user`
- `current_tenant`
- `tenants`

处理规则：

- 用户没有 active 租户时拒绝登录。
- 用户只有一个 active 租户时直接选中。
- 用户有多个 active 租户时进入租户选择。
- 登录成功后写入 `SEKAI_PLATFORM_AUTH` HttpOnly Cookie。
- 切换租户后重新签发 token 并刷新 Cookie。

邀请规则：

- `admin` 和 `super_admin` 可以邀请普通用户。
- 只有 `super_admin` 可以授予 `admin` 或 `super_admin`。
- 新用户默认密码为 QQ 号后六位。
- 重复邀请同一用户且角色相同时保持幂等。
- 用户已属于当前租户但角色不同的，返回冲突错误。

## 资产读取

列表接口支持分页：

- `page` 从 1 开始。
- `page_size` 范围 1 到 100。
- 结果窗口不得超过 10000。

过滤能力：

| 接口 | 过滤 |
|---|---|
| `/api/story-groups` | `story_type`、`keyword` |
| `/api/stories` | `story_group_id`、`story_type`、`keyword`、`has_translation` |
| `/api/stories/{storyId}/translation-versions` | 当前租户 |
| `/api/translation-versions/{translationVersionId}` | 当前租户 |
| `/api/translation-versions/{translationVersionId}/lines` | 当前租户 |

跨租户翻译版本和翻译行返回 404。

`/api/stories` 的 `has_translation` 为可选布尔值。`true` 只返回当前租户存在未删除翻译版本的剧情，`false` 只返回当前租户不存在未删除翻译版本的剧情；不传时不过滤。

## 搜索

请求：

```text
GET /api/search?keyword=...&page=1&page_size=20
```

规则：

- `keyword` 去除首尾空白后不能为空。
- 同时搜索共享原文和当前租户译文。
- 原文不绑定租户。
- 译文必须按当前 `tenant_id` 过滤。
- 结果按行返回。
- 命中原文时，当前租户存在译文的原文行优先返回；优先组内继续按搜索相关性和稳定字段排序。
- 每条结果返回剧情、剧情集、剧情类型、说话人、行号、命中文本、高亮文本。
- 命中原文时返回当前租户同一原文行的译文上下文。
- 命中译文时返回对应原文上下文。

## 搜索索引重建

`POST /api/search/index/rebuild` 由当前租户 `super_admin` 触发。

规则：

- API Service 校验用户角色。
- Search Service 写入后台队列。
- 接口返回 `202 Accepted`。
- 后台串行执行索引重建。
- 执行结果写入服务日志。

## 同步

`POST /api/sync/jobs` 由当前租户 `admin` 或 `super_admin` 触发。

规则：

- 同一时间只允许一个原文同步任务运行。
- 单条 scenario 下载或解析失败时记录失败样本并继续。
- 如果没有任何 scenario 成功同步，任务标记为失败。
- 失败后不自动重试。

## 历史译文导入

`POST /api/import/translation-versions` 只接受 JSON。

导入项字段：

- `story_type`
- `scenario_id`
- `title`
- `metadata.staff`
- `lines[].line_no`
- `lines[].text`
- `lines[].speaker`
- `lines[].metadata`

规则：

- 写入当前租户。
- 一次请求可导入多个剧情。
- 剧情通过 `story_type + scenario_id` 匹配。
- 翻译行通过 `line_no` 匹配原文行。
- 同一租户同一剧情每次导入创建新的 `version_no`。
- 任意项校验失败时整批不写入。
- 事务提交后刷新对应译文搜索索引。

## 抢活

### 规则

- 业务接口使用当前登录态中的当前租户，客户端不能传入租户 ID。
- 普通用户只能读取 `published` 任务；管理员可以创建、编辑、发布和取消当前租户任务。
- 管理员角色包括 `admin` 和 `super_admin`。
- 每个任务最多包含翻译（合意）、校对、时轴、轴校、嵌字五个职能名额。
- 用户可以在同一任务中勾选多个职能，并设置志愿顺序。
- 一次抢活提交按志愿顺序最多命中一个职能名额。
- 同一用户已抢到一个职能后，允许再次抢同一任务下其他剩余职能。
- 职能名额抢活成功后写入 `ClaimAssignment`，普通任务和 Demo 任务使用同一张结果表。
- 抢活结果只约束每个 `task_role_id` 一个有效结果，不约束同一 `task_id + user_id`。
- 任务列表和抢活结果需要展示抢到用户的昵称。
- Demo 任务写入同一套抢活表，验证码、排队、判定、结果和记录查询体验与普通任务一致。
- 前端抢活大厅默认勾选展示 Demo；`include_demo=true` 时后端确保当前租户存在一个等待最多 1 分钟即可抢的 Demo 任务。
- Demo 任务解锁后 5 分钟自动软删除，不做独立数据隔离。
- 抢活请求必须传入 `captcha_verify_param`，并原样从阿里云验证码客户端回调传给服务端。
- 抢活顺序以服务端记录的请求到达顺序为准，不以阿里云验证码二次校验完成时间为准。
- API Service 记录服务端到达时间，Claim Service 持久化 attempt 后放入队列，由单线程消费者按到达序号逐个消费。

### 验证码配置

`GET /api/claiming/captcha/config` 返回前端初始化阿里云验证码所需配置。

```json
{
  "provider": "aliyun",
  "region": "cn",
  "prefix": "captcha-prefix",
  "scene_id": "captcha-scene-id",
  "script_url": "https://o.alicdn.com/captcha-frontend/aliyunCaptcha/AliyunCaptcha.js",
  "mode": "popup",
  "encrypted_scene_id": "base64-iv-plus-ciphertext",
  "encrypted_scene_id_expires_at": "2026-05-22T12:05:00Z"
}
```

一期默认 `region = "cn"`，服务端验签 endpoint 默认 `captcha.cn-shanghai.aliyuncs.com`，部署环境可以覆盖。验证码场景在阿里云控制台配置为拼图验证；服务端调用 `VerifyIntelligentCaptcha` 时传入 `CaptchaVerifyParam`，并传入服务端配置的 `SceneId`。`encrypted_scene_id` 和 `encrypted_scene_id_expires_at` 在配置了 `Captcha:EKey` 时返回，否则为 `null`。接口不得返回 ekey、RAM AccessKey、AccessKey Secret 或原始验证码参数。

### 服务端时间

`GET /api/claiming/server-time` 返回：

```json
{
  "server_time": "2026-05-22T12:00:00Z"
}
```

### 任务列表和详情

`GET /api/claiming/tasks` 支持过滤：

- `include_demo`：是否返回系统生成的 Demo 任务。
- `role_key`：职能键。
- `status`：任务状态。
- `page` 和 `page_size`：分页参数。

任务列表默认按 `unlock_at` 从新到旧返回；解锁时间相同的任务按 `task_id` 从大到小返回。

`GET /api/claiming/tasks/{claimTaskId}` 返回单个任务详情。列表和详情中的任务对象保持同一结构：

```json
{
  "task_id": 1,
  "title": "任务标题",
  "description": "任务说明",
  "word_count": 1200,
  "deadline_at": "2026-05-23T12:00:00Z",
  "unlock_at": "2026-05-22T12:00:00Z",
  "status": "published",
  "is_demo": false,
  "roles": [
    {
      "task_role_id": 1,
      "role_key": "timing",
      "role_label": "时轴",
      "sort_order": 3,
      "status": "assigned",
      "assignment": {
        "assignment_id": 1,
        "user_id": 10001,
        "nickname": "示例用户",
        "assigned_at": "2026-05-22T12:00:01Z"
      }
    }
  ]
}
```

列表响应：

```json
{
  "items": [],
  "total": 0,
  "page": 1,
  "page_size": 20
}
```

### 抢活提交

`POST /api/claiming/tasks/{claimTaskId}/claim` 请求：

```json
{
  "captcha_verify_param": "...",
  "role_choices": [
    {
      "task_role_id": 1,
      "preference_order": 1
    },
    {
      "task_role_id": 2,
      "preference_order": 2
    }
  ]
}
```

响应：

```json
{
  "result": "succeeded",
  "task_id": 1,
  "attempt_id": 1,
  "assigned_task_role_id": 1,
  "assignment_id": 1,
  "server_time": "2026-05-22T12:00:00Z"
}
```

`result` 取值：

| 值 | 说明 |
|---|---|
| `succeeded` | 抢活成功 |
| `not_unlocked` | 任务未解锁 |
| `no_available_role` | 所选志愿都已无可抢名额 |
| `captcha_failed` | 验证码二次校验失败 |
| `cancelled` | 任务已取消 |
| `forbidden` | 无权限 |
| `invalid_request` | 请求不合法 |

接口在抢活请求成功入队并完成消费后返回 `200`。如果服务端等待队列消费超时，可返回 `202` 和 `result = "pending"`，前端后续通过任务列表和抢活记录查询兜底。

Milestone 4 后端暂使用验证码 stub：请求仍必须传入非空 `captcha_verify_param`，该参数只短期存在于队列 envelope 并传给 verifier，不写入数据库或任何查询响应；审计字段会显示 `M4_STUB_ACCEPTED`。真实阿里云二次验签在 Milestone 5 接入。

### 我的抢活结果

`GET /api/claiming/my-assignments` 返回当前用户已抢到的任务和职能，包含普通任务和 Demo 任务。

```json
{
  "items": [
    {
      "assignment_id": 1,
      "task_id": 1,
      "task_title": "任务标题",
      "task_role_id": 1,
      "role_key": "timing",
      "role_label": "时轴",
      "assigned_at": "2026-05-22T12:00:01Z"
    }
  ]
}
```

### 抢活尝试记录

`GET /api/claiming/attempts` 允许所有当前租户成员查看所有任务的抢活尝试记录，包含普通任务和 Demo 任务。支持过滤：

- `task_id`。
- `user_id`。
- `result`。
- `page`。
- `page_size`。

普通用户可见字段只包含公开复盘字段，不返回验证码原始参数、AccessKey、完整 IP、Authorization Header 或原始敏感请求体。

```json
{
  "items": [
    {
      "attempt_id": 1,
      "task_id": 1,
      "task_title": "任务标题",
      "user": {
        "user_id": 10001,
        "nickname": "示例用户"
      },
      "arrival_sequence": 1,
      "received_at": "2026-05-22T12:00:00Z",
      "decided_at": "2026-05-22T12:00:01Z",
      "result": "succeeded",
      "assigned_task_role_id": 1,
      "assigned_role_label": "时轴",
      "role_choices": [
        {
          "task_role_id": 1,
          "role_key": "timing",
          "role_label": "时轴",
          "preference_order": 1,
          "result": "assigned"
        }
      ]
    }
  ]
}
```

`role_choices[].result` 取值为 `pending`、`assigned`、`already_claimed`、`skipped_after_assignment`、`not_evaluated` 或 `invalid_choice`。`not_evaluated` 表示本次尝试因任务未解锁、任务取消、权限失效或验证码失败等任务级原因，没有进入逐个志愿判定。

`GET /api/claiming/admin/attempts` 只允许当前租户 `admin` 和 `super_admin` 调用，在公开字段基础上额外返回：

```json
{
  "client_ip": "203.0.113.10",
  "trace_id": "trace-001",
  "captcha_request_id": "aliyun-request-id",
  "captcha_code": "Success",
  "captcha_verify_code": "T001",
  "captcha_certify_id": "captcha-certify-id",
  "diagnostic_summary": "验证码通过，命中第一志愿。"
}
```

### 管理端任务

`POST /api/claiming/admin/tasks` 创建任务：

```json
{
  "title": "任务标题",
  "description": "任务说明",
  "word_count": 1200,
  "deadline_at": "2026-05-23T12:00:00Z",
  "unlock_at": "2026-05-22T12:00:00Z",
  "role_keys": [
    "translation_approval",
    "proofreading",
    "timing"
  ]
}
```

`PATCH /api/claiming/admin/tasks/{claimTaskId}` 更新草稿或未取消任务的可编辑字段，`role_keys` 表示更新后的职能集合。已被抢到的职能不得被删除。

`POST /api/claiming/admin/tasks/{claimTaskId}/publish` 发布任务。发布后普通成员可见。

`POST /api/claiming/admin/tasks/{claimTaskId}/cancel` 取消任务。取消后不可继续抢活。

管理端创建、更新、发布和取消成功后返回任务对象。
