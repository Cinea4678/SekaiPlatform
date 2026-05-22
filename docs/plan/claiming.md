# 抢活模块实施计划

## 定位

抢活模块用于把字幕组任务从临时开表改为平台内准点开放，由组员按职能抢活。本文是实现计划，负责把 `docs/design/claiming.md` 的业务设计拆成后端、前端、测试和交付步骤。

本文统一使用“抢活”作为正式业务术语。技术命名中的 `claim`、`claiming` 和 Claim Service 对应中文“抢活”。正式 API 合同以后续 Apifox 项目 `8210187` 为准，仓内 `docs/design/interface.md` 只保留语义概览。

## 已确认口径

- 一期只支持一种抢活任务，不提供剧情活动。
- 每个任务最多五个职能名额：翻译（合意）、校对、时轴、轴校、嵌字。
- 管理员创建任务时可以取消不需要的职能。
- 用户一次抢活可以勾选多个职能，并设置志愿顺序。
- 一次抢活提交最多命中一个职能名额；第一志愿不可用时按顺序尝试后续志愿。
- 同一用户抢到一个职能后，允许继续抢同一任务下其他剩余职能。
- 抢活顺序以服务端记录的请求到达顺序为准，不以阿里云验证码二次校验完成时间为准。
- API Service 记录服务端到达时间，Claim Service 持久化 attempt 后放入队列，由单线程消费者按到达序号逐个消费。
- Demo 与普通任务共用同一套任务表、职能名额表、抢活结果表、抢活尝试表和志愿项表。
- Demo 使用同一套阿里云拼图验证码、排队判定、结果写入和记录查询流程。
- Demo 任务按租户每分钟滚动维护，用户打开大厅时能看到一个等待最多 1 分钟即可抢的 Demo。
- Demo 任务解锁 5 分钟后自动软删除，保留抢活记录和审计外键历史。
- 所有当前租户成员可以查看同租户所有任务的抢活尝试记录，包含普通任务和 Demo 任务。
- 普通抢活记录不返回完整 IP；管理员审计记录返回完整客户端 IP。
- 阿里云验证码一期默认中国内地 `cn`，服务端 endpoint 默认 `captcha.cn-shanghai.aliyuncs.com`。
- 一期不使用 WebSocket、SSE 或结果广播；页面依赖抢活接口返回、任务列表刷新和抢活记录查询。

## 一期范围

实现：

- 抢活大厅：普通任务、Demo 任务、倒计时、职能状态、抢到用户昵称。
- 抢活交互：多职能勾选、志愿排序、阿里云拼图验证码、提交抢活。
- 我的抢活结果：当前用户已抢到的任务和职能。
- 抢活记录：所有成员可查看同租户所有任务 attempts 的公开复盘视图。
- 管理后台：任务创建、编辑、发布、取消、审计日志查看。
- 后端 Claim Service：任务管理、Demo 生成、验证码验签、排队判定、结果写入、记录查询。
- API Service 代理：外部登录态校验、当前租户校验、内部 token 调用 Claim Service。
- Redis 队列和 PostgreSQL 兜底一致性。
- 后端集成测试和前端关键冒烟。

暂不实现：

- 剧情活动。
- 抽签、冷却时间、机器人过滤。
- 任务完成后的翻译、校对、合意、发布工作流。
- 撤销抢活结果、转让任务、改派和管理员手工指定抢到用户。
- WebSocket、SSE 或其他结果广播。
- 多人协作同一职能名额。
- 独立移动端适配。

## 用户流程

普通抢活流程：

1. 组员进入抢活大厅。
2. 页面读取服务器时间，校准倒计时。
3. 用户查看任务下的职能名额和当前抢活结果。
4. 到达解锁时间后，用户勾选一个或多个职能。
5. 用户调整志愿顺序。
6. 用户点击“抢活”并完成阿里云拼图验证码。
7. 前端提交任务 ID、志愿顺序和 `captcha_verify_param`。
8. 后端按请求到达顺序入队并串行判定。
9. 页面展示成功、未抢到、未解锁、验证码失败或任务取消。
10. 页面刷新任务状态，用户可在抢活记录中复盘到达序号和判定结果。

Demo 流程：

- Demo 任务由系统滚动维护，写入 `claim_tasks`。
- 任务大厅默认勾选展示 Demo；请求 `include_demo=true` 时，后端确保当前租户存在一个晚于当前时间且不超过 1 分钟后解锁的 Demo。
- 已解锁 Demo 保留 5 分钟，到期后由后台清理或下一次 Demo 查询设置 `deleted_at` 软删除。
- Demo 与普通任务使用同一视觉、验证码、排队、判定和记录查询模型。
- 页面可以把 Demo 区域标识为“模拟体验”，但抢活记录列表不需要按 Demo 严格隔离。

管理员流程：

1. 管理员创建任务，填写标题、字数、DDL、解锁时间和任务说明。
2. 管理员选择需要开放的职能名额。
3. 管理员保存草稿或发布任务。
4. 发布后普通用户可在抢活大厅看到任务。
5. 管理员可取消任务。
6. 管理员可查看公开抢活记录和额外审计字段。

## 接口合同

外部接口：

| Method | Path | 用途 |
|---|---|---|
| GET | `/api/claiming/server-time` | 读取服务器时间 |
| GET | `/api/claiming/tasks` | 任务列表，支持 `include_demo` |
| GET | `/api/claiming/tasks/{claimTaskId}` | 任务详情 |
| POST | `/api/claiming/tasks/{claimTaskId}/claim` | 按志愿顺序抢活 |
| GET | `/api/claiming/my-assignments` | 当前用户抢活结果 |
| GET | `/api/claiming/attempts` | 同租户所有任务抢活尝试记录 |
| GET | `/api/claiming/captcha/config` | 阿里云验证码客户端配置 |
| POST | `/api/claiming/admin/tasks` | 管理员创建任务 |
| PATCH | `/api/claiming/admin/tasks/{claimTaskId}` | 管理员更新任务 |
| POST | `/api/claiming/admin/tasks/{claimTaskId}/publish` | 管理员发布任务 |
| POST | `/api/claiming/admin/tasks/{claimTaskId}/cancel` | 管理员取消任务 |
| GET | `/api/claiming/admin/attempts` | 管理员审计日志 |

抢活请求：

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

抢活结果值：

| 值 | 说明 |
|---|---|
| `succeeded` | 抢活成功 |
| `no_available_role` | 所选志愿都已无可抢名额 |
| `not_unlocked` | 任务未解锁 |
| `captcha_failed` | 验证码二次校验失败 |
| `cancelled` | 任务已取消 |
| `forbidden` | 无权限 |
| `invalid_request` | 请求不合法 |

公开抢活记录可见字段：

- 任务 ID、任务标题。
- 用户 ID、用户昵称。
- 到达序号、请求到达时间、判定时间。
- 最终结果、命中职能。
- 职能志愿列表和每个志愿项结果。

公开抢活记录不得返回：

- 阿里云验证码原始参数。
- AccessKey 或任何 Secret。
- 完整 IP。
- Authorization Header。
- 原始敏感请求体。

管理员审计视图可以额外返回：

- 完整客户端 IP。
- trace ID。
- 阿里云验证码 RequestId、Code、VerifyCode 和 CertifyID。
- 必要的排障摘要。

## 数据模型

新增实体：

- `ClaimTask`
- `ClaimTaskRole`
- `ClaimAssignment`
- `ClaimAttempt`
- `ClaimAttemptChoice`

新增表：

- `claim_tasks`
- `claim_task_roles`
- `claim_assignments`
- `claim_attempts`
- `claim_attempt_choices`

落库规则：

- `claim_tasks` 表示抢活任务项目，不直接表示名额。
- `claim_tasks.is_demo` 标识系统生成的 Demo 任务。
- `claim_tasks.created_by` 对系统生成 Demo 任务可为空。
- `claim_task_roles` 表示任务下的职能名额，每个任务最多五条。
- `claim_assignments` 表示抢活结果，普通任务和 Demo 任务都写入。
- `claim_attempts` 表示一次抢活提交，普通任务和 Demo 任务都写入。
- `claim_attempt_choices` 表示一次提交里的职能志愿项。
- PostgreSQL 对 `task_role_id` 的唯一有效抢活结果作为最终兜底。
- 不增加 `UNIQUE(task_id, user_id)` 约束；同一用户可在同一任务下抢到多个不同职能。

实体和 DbContext 修改位置：

- `database/Entities.cs`
- `database/SekaiPlatformDbContext.cs`
- `database/migrations/`

## 后端实施

### 1. Claim Service 骨架

- 新增 `apps/claim-service/SekaiPlatform.ClaimService.csproj`。
- 加入 `SekaiPlatform.sln`。
- 接入 shared Web 基础能力、日志、配置、健康检查和内部 token 校验。
- 只接受 API Service 的内部调用，不暴露公网入口。
- 接入 PostgreSQL、Redis 和阿里云验证码配置。

### 2. API Service 代理

- 在 API Service 暴露 `/api/claiming/...`。
- 校验外部用户 token 和当前租户。
- 校验管理员接口的租户角色。
- 生成带 `claim.*` scope 的内部 token 调用 Claim Service。
- 对抢活提交接口增加基础限流。
- 对外统一错误格式和 trace ID。

### 3. 任务管理

- 管理员创建任务时默认展示五个职能，允许取消不需要的职能。
- 普通任务由管理员创建，Demo 任务由系统生成。
- 发布任务后普通成员可见。
- 取消任务后不可继续抢活。
- 任务读取接口返回每个职能名额的状态和抢到用户昵称。

### 4. Demo 生成

- Claim Service 提供 Demo 生成或滚动维护逻辑。
- Demo 任务写入 `claim_tasks`，并设置 `is_demo = true`。
- Demo 职能名额写入 `claim_task_roles`。
- Demo 抢活写入 `claim_assignments`、`claim_attempts` 和 `claim_attempt_choices`。
- Demo 记录进入公开抢活记录接口。
- Claim Service 每分钟清理解锁超过 5 分钟的 Demo 任务，并通过 `deleted_at` 软删除保留审计历史。

### 5. 阿里云验证码

- 引入 `AlibabaCloud.SDK.Captcha20230305`。
- 封装 `AliyunCaptchaVerifier`，并保留 `m4-stub` 作为本地和默认自动化测试 provider。
- 配置项包含 `Captcha:VerifierProvider`、`Captcha:Region`、`Captcha:Prefix`、`Captcha:SceneId`、`Captcha:Endpoint`、RAM AccessKey、超时、`Captcha:EKey` 和 `Captcha:EncryptedSceneIdTtlSeconds`。
- 服务端请求传入 `CaptchaVerifyParam` 和服务端配置的 `SceneId`。
- 只有 `Body.Success == true` 且 `Body.Result.VerifyResult == true` 时判定通过。
- 不重试同一个 `captcha_verify_param`；SDK 异常或阿里云拒绝统一落为 `captcha_failed`。
- 验证场景在阿里云控制台配置为拼图验证。
- 一期默认 `Captcha:Region = cn`，`Captcha:Endpoint = captcha.cn-shanghai.aliyuncs.com`，部署环境可覆盖。
- 使用 `Captcha:EKey` 按 AES-256-CBC + PKCS7 生成 `encrypted_scene_id`，验证码配置接口返回加密值和过期时间。
- 日志只记录 RequestId、Code、VerifyCode、CertifyID、trace ID 和脱敏排障摘要，不记录原始 `captcha_verify_param`、ekey 或 AccessKey。
- 真实阿里云 smoke 通过 `SEKAI_LIVE_ALIYUN_CAPTCHA=1` 和环境变量手动开启，不纳入默认 CI。

### 6. 抢活队列

- 使用 Redis Stream 或 List 承载抢活队列。
- API Service 收到抢活请求后先固定 `received_at`，Claim Service 在任务级事务锁内分配 `arrival_sequence`。
- 队列项包含 attempt ID 和瞬时验证码参数；验证码原始参数只允许短期存在于队列 envelope，不写入 PostgreSQL、日志或任何查询响应。
- Claim Service 使用单线程消费者按 `arrival_sequence` 逐个消费。
- 消费者先做任务状态、租户成员、解锁时间和志愿合法性校验。
- 消费者再调用阿里云做验证码二次校验。
- 验证通过后按 `preference_order` 查找第一个仍可抢的职能名额。
- 命中职能后写入 `claim_assignments`，后续志愿标记为 `skipped_after_assignment`。
- 所有志愿不可用时返回 `no_available_role`。
- HTTP 请求入队后等待本次队列项消费完成再返回结果。
- 等待超时时，前端以任务列表和抢活记录查询为准。

### 7. 抢活记录和审计

- `GET /api/claiming/attempts` 对所有当前租户成员开放。
- 公开记录接口支持按任务、用户、结果、分页筛选。
- 公开记录接口只返回复盘字段。
- `GET /api/claiming/admin/attempts` 只对管理员开放。
- 管理员审计接口在公开字段基础上返回完整客户端 IP、trace ID、验证码 RequestId、Code、VerifyCode、CertifyID 和排障摘要。
- Demo attempts 与普通任务 attempts 一起查询，不做严格隔离。

## 前端实施

### 1. API Client

新增 `web/src/api/claiming.ts`：

- 服务端时间。
- 验证码配置，包含 `encrypted_scene_id` 和 `encrypted_scene_id_expires_at`。
- 任务列表和任务详情。
- 任务管理创建、编辑、发布、取消。
- 抢活提交。
- 我的抢活结果。
- 抢活记录。
- 管理员审计日志。

Milestone 5 先实现验证码配置读取；完整任务列表、抢活提交和记录页面在后续前端里程碑继续补齐。

### 1.1 验证码初始化

- 在 `web/index.html` 放置全局 `__sekaiLoadAliyunCaptchaScript` loader。
- loader 只接收业务页面传入的后端 config，不在页面加载时自动请求后端，避免登录页产生未授权请求。
- loader 设置 `window.AliyunCaptchaConfig = { region, prefix }` 并只动态注入一次官方 JS。
- 在 `web/src/lib/aliyunCaptcha.ts` 提供 `initAliyunClaimCaptcha`，统一传入 `SceneId`、可选 `EncryptedSceneId`、`mode`、元素选择器、按钮选择器和回调。
- 成功回调只把 `captchaVerifyParam` 交给调用方，调用方再原样提交抢活接口。

### 2. 路由

新增页面：

- `/claims`：抢活大厅。
- `/claims/:taskId`：任务详情和抢活反馈。
- `/claims/mine`：我的抢活结果。
- `/claims/attempts`：抢活记录。
- `/admin/claiming/tasks`：抢活任务管理。
- `/admin/claiming/attempts`：抢活审计日志。

导航：

- 普通成员主导航展示“抢活大厅”和“抢活记录”。
- “我的抢活结果”可放在抢活模块内的次级入口。
- 管理员入口放在管理分组。

### 3. 抢活大厅

- 页面加载后调用服务端时间接口，计算本地时间偏移。
- 倒计时使用校准后的服务器时间。
- 任务卡片展示标题、说明、字数、DDL、解锁时间、职能名额和抢到用户昵称。
- Demo 可以在大厅中标识为“模拟体验”。
- 职能状态包括未开放、可抢、抢活中、已抢完、任务已取消。
- 倒计时归零后重新读取任务状态。
- 页面定时刷新任务列表。

### 4. 多志愿交互

- 用户可勾选一个或多个职能名额。
- 用户可调整志愿顺序。
- 提交前校验至少选择一个职能，且志愿顺序不重复。
- 点击抢活后唤起阿里云拼图验证码。
- 验证成功后立即提交抢活请求。
- 抢活中禁用当前任务的抢活控件，避免重复提交。
- 结果展示成功、未抢到、未解锁、验证码失败或任务取消。

### 5. 阿里云验证码组件

- 新增 `AliyunCaptcha.vue` 或组合式函数。
- 动态加载阿里云验证码 JS，不本地托管该脚本。
- 页面初始化尽量前置，避免到点后再加载资源。
- 使用 `mode: "popup"`。
- 成功回调取得 `captcha_verify_param` 后交给抢活提交逻辑。
- 失败回调展示可重试状态。

### 6. 抢活记录

- `/claims/attempts` 默认展示同租户所有任务 attempts。
- 支持按任务、用户、结果筛选和分页。
- 展示到达序号、请求到达时间、判定时间、用户昵称、志愿顺序、命中职能和最终结果。
- 不展示验证码原始参数、完整 IP、Authorization Header 或原始敏感请求体。
- Demo 记录可自然混在列表中；如果页面上需要提示，可用任务标题或任务来源弱标识。

### 7. 管理后台

- 任务表单字段保持简单：标题、字数、DDL、解锁时间、说明、职能勾选。
- 管理员可以保存草稿、发布和取消任务。
- 管理员审计日志在公开抢活记录基础上展示完整客户端 IP、trace ID、验证码 RequestId、Code、VerifyCode、CertifyID 和排障摘要。

## 交付顺序

### Milestone 1：合同收口

- 收紧 `docs/design/claiming.md`、`docs/design/data-model.md`、`docs/design/interface.md` 和 `docs/design/security-model.md`。
- 在 Apifox 项目 `8210187` 建立抢活接口合同。
- 明确验证码默认 `cn` / `captcha.cn-shanghai.aliyuncs.com`、阿里云拼图场景配置、管理员审计完整 IP 可见；Demo 清理口径后续调整为解锁 5 分钟后软删除。

### Milestone 2：数据和服务骨架

- 新增 Claim Service。
- 新增 EF Core 实体和 migration。
- 接入内部 token scope。
- API Service 增加代理路由。
- Docker Compose 和配置样例增加 Redis、Claim Service 和验证码配置。

### Milestone 3：任务和 Demo

- 实现任务读取。
- 实现管理员任务创建、编辑、发布和取消。
- 实现 Demo 生成或滚动维护。
- 实现任务详情中的职能名额和抢到用户昵称。

### Milestone 4：抢活核心链路

- 使用 Redis List 实现抢活请求入队，HTTP 请求等待本次消费完成，超时返回 `202 pending`。
- 实现单线程消费者和启动恢复，重复队列项按数据库 `pending` 状态幂等跳过。
- 实现多志愿判定，同一用户可分多次抢同任务剩余职能。
- 实现 PostgreSQL 唯一结果兜底。
- 实现公开抢活记录和管理员审计日志。
- 增加 `not_evaluated` 志愿项结果，用于任务级失败。
- 验证码暂使用 Milestone 4 stub，`Captcha:VerifierProvider = m4-stub`；请求必须携带非空 `captcha_verify_param`，队列 envelope 会把该参数传给 verifier 并写入明确 stub 审计字段；真实阿里云 SDK 留到 Milestone 5。

### Milestone 5：验证码

- 后端接入阿里云验证码 .NET SDK。
- 前端接入 Web/H5 V3 验证码。
- 完成验证码成功、失败、超时和重复提交处理。

### Milestone 6：前端页面

- 完成抢活大厅、任务详情、我的抢活结果、抢活记录、任务管理和审计日志页。
- 完成定时刷新和倒计时校准。
- 完成前端冒烟和关键 E2E。

### Milestone 7：联调上线

- 本地 Docker Compose 完整联调。
- 阿里云验证码真实环境联调。
- 并发抢活验收。
- Demo 每分钟滚动和解锁 5 分钟后软删除策略验收。
- 生产配置说明和部署冒烟。
- 提供 `scripts/claiming-smoke.sh` 作为抢活专项冒烟：默认验证健康检查、验证码配置、Demo、管理员任务管理；显式 `CLAIM_SMOKE_RUN_CLAIMS=1` 时验证并发抢活、同用户多职能、公开 attempts 和管理员审计。

## 验证计划

后端：

```bash
dotnet build SekaiPlatform.sln
dotnet test tests/integration-tests/SekaiPlatform.IntegrationTests.csproj
docker compose config
```

前端：

```bash
cd web
pnpm lint
pnpm build
```

后端测试覆盖：

- 未登录不可访问抢活接口。
- 无当前租户不可访问抢活接口。
- 非当前租户任务不可访问。
- 普通用户不可创建和发布任务。
- 管理员可创建、编辑、发布和取消任务。
- 创建任务时可选择五个职能中的任意子集。
- Demo 任务写入同一套正式表。
- 未解锁职能名额不可抢。
- 同一职能名额并发抢活只有一个成功。
- 不同职能名额互不影响。
- 同一用户可分多次抢同一任务下不同职能。
- 一次提交可以包含多个职能志愿。
- 多志愿提交按志愿顺序命中第一个可抢职能。
- 命中一个职能后不继续占用后续志愿。
- 验证码失败不产生抢活结果。
- 请求到达早但验证码二次校验慢时，仍按到达顺序判定。
- 所有成员可查询同租户所有任务 attempts。
- 普通 attempts 接口不返回敏感字段。
- 管理员审计接口返回完整客户端 IP 和排障字段。

联调验收：

- 创建普通任务，只启用部分职能。
- Demo 任务可完成完整抢活流程。
- 多浏览器并发抢同一职能，只有一个成功。
- 多浏览器分别抢不同职能，各自产生结果。
- 第一志愿已被抢走时自动尝试第二志愿。
- 完成阿里云拼图验证后抢活成功。
- 抢活大厅刷新后展示最新抢活结果。
- 抢活记录展示普通任务和 Demo 任务 attempts。
- 管理员审计日志可追溯首个成功请求。

## 风险和待确认

- Demo 写入正式表后仍会留下 attempts 和 assignments 历史；当前只软删除过期任务，后续如果历史表增长明显，需要补归档治理。
- 单线程消费者会限制峰值吞吐，一期可接受；后续如有需要可按租户或任务分片队列。
- 多副本部署 Claim Service 时，需要租约或 leader election 保证同一队列只有一个活跃消费者。
- Redis 队列与 PostgreSQL 结果需要补偿策略，最终以 PostgreSQL 抢活结果为准。
- HTTP 请求等待队列消费可能超时，前端需要依赖任务列表和抢活记录兜底。
- 客户端毫秒倒计时无法替代服务端判定，需要避免在文案中承诺客户端时间绝对准确。
- 阿里云验证码脚本必须从官方地址动态加载，不能本地托管。
- 字数和 DDL 一期先作为展示字段；是否参与筛选、排序、提醒后续再定。
