# 抢活模块设计文档

## 定位

抢活模块用于把字幕组任务从临时开表改为准点开放，由组员按职能抢活。模块只处理任务预告、倒计时、按职能抢活、验证码接入和后台审计日志，不处理翻译、校对、时轴、轴校、嵌字等任务完成后的协作工作流。

本文统一使用“抢活”作为正式业务术语。技术命名中的 `claim`、`claiming` 和 Claim Service 对应中文“抢活”。

## 业务范围

一期处理：

- 管理员提前创建正式任务，配置字数、DDL、解锁时间和需要开放的职能名额。
- 每个任务最多包含五个职能名额：翻译（合意）、校对、时轴、轴校、嵌字。
- 管理员创建任务时可以取消不需要的职能。
- 组员在任务大厅查看正式任务和 Demo 任务。
- 到达解锁时间后，组员勾选一个或多个职能、设置志愿顺序，并完成阿里云拼图验证码后抢活。
- Demo 任务由系统生成并写入同一套抢活表；任务大厅请求 `include_demo=true` 时会按当前租户滚动维护一个等待最多 1 分钟即可抢的 Demo 任务。
- Demo 任务解锁后保留 5 分钟，随后由后台清理或下一次 Demo 查询软删除；除任务来源是 Demo 外，用户体验、验证码、排队、抢活结果和记录查询流程与普通任务一致。
- 所有组员可查看同租户所有任务的抢活尝试记录。
- 管理员可查看任务抢活结果和包含排障字段、完整客户端 IP 的抢活审计日志。

暂不处理：

- 剧情活动。
- 抽签、冷却时间和机器人过滤。
- 翻译、校对、合意、发布等后续作业状态流。
- 撤销抢活结果、转让任务和管理员改派。
- WebSocket、SSE 或其他结果广播。
- 移动端专项适配。

## 核心模型

- `claim_tasks` 表示一个抢活任务项目，普通任务和 Demo 任务都写入该表。
- `claim_task_roles` 表示任务下的一个职能名额。
- 一个任务最多创建五条 `claim_task_roles`，每个职能最多一条。
- 每个职能名额最多产生一个有效抢活结果。
- 抢活任务归属当前租户，用户只能查看和抢活当前租户任务。
- 同一用户允许在同一任务中抢到多个不同职能，但一次提交最多命中一个职能。
- `claim_assignments` 记录职能名额的最终抢活结果，包含普通任务和 Demo 任务。
- `claim_attempts` 记录每次抢活提交，用于审计和异常复盘，包含普通任务和 Demo 任务。
- `claim_attempt_choices` 记录一次提交中的职能志愿顺序和逐项判定结果。
- Demo 任务沿用同一展示、验证码、排队、判定、结果和记录模型，不使用单独的数据表。
- 抢活判定以请求到达 API Service 的顺序为准，客户端倒计时只用于展示。

## 职能名额

| `role_key` | 展示名 | 名额 |
|---|---|---:|
| `translation_approval` | 翻译（合意） | 1 |
| `proofreading` | 校对 | 1 |
| `timing` | 时轴 | 1 |
| `timing_review` | 轴校 | 1 |
| `typesetting` | 嵌字 | 1 |

任务创建时默认展示五个职能，管理员取消不需要的职能后，只为保留的职能创建 `claim_task_roles`。

普通用户抢活时可以勾选多个职能，并为这些职能设置志愿顺序。一次抢活提交最多产生一个抢活结果：Claim Service 按志愿顺序选择第一个仍可抢的职能名额。同一用户已抢到某个职能后，仍可再次提交抢同一任务下的其他剩余职能；系统不增加“同一任务每个用户只能抢一个职能”的业务约束。

## 解锁规则

普通任务：

- 管理员配置 `unlock_at`。
- `unlock_at` 前不可抢活。
- `unlock_at` 到达后，状态为 `published` 且尚未被抢到的职能名额可抢活。
- 抢活提交是否已解锁使用 API Service 记录的服务端到达时间判定，不接受客户端提交的时间作为依据。

Demo 任务：

- 系统按服务器时间滚动维护 Demo 任务记录。
- 任务大厅请求 `include_demo=true` 时，Claim Service 会确保当前租户存在一个 `unlock_at` 晚于当前时间且不超过 1 分钟后的 Demo 任务。
- 已解锁 Demo 任务保留 5 分钟；到期后设置 `deleted_at` 软删除，保留抢活记录和审计外键历史。
- 每个周期内用户可以体验一次完整流程。
- Demo 成功写入同一套抢活结果表和抢活记录表。
- Demo 记录可以在任务标题、任务来源或 `is_demo` 字段中标识；抢活记录列表不强制展示 `is_demo`。
- Demo 记录不做独立隔离；过期 Demo 任务从任务列表和详情中隐藏。

## 抢活判定

抢活任务：

1. 用户勾选一个或多个职能名额，并调整志愿顺序。
2. 用户点击抢活后唤起阿里云拼图验证码。
3. 前端在验证码通过回调中取得 `captcha_verify_param`。
4. 前端将 `captcha_verify_param`、任务 ID 和按顺序排列的职能志愿原样提交给后端。
5. API Service 记录请求到达时间，并转发给 Claim Service。
6. Claim Service 落库抢活尝试、分配到达序号，并把队列项写入 Redis List。
7. Claim Service 调用阿里云 `VerifyIntelligentCaptcha` 做服务端二次校验。
8. 验证通过后，Claim Service 按用户志愿顺序寻找第一个仍可抢的职能名额。
9. 找到可抢职能时写入抢活结果并返回成功；所有志愿都已被抢走时返回未抢到。

抢活顺序以服务端记录的请求到达顺序为准，不以阿里云验证码二次校验完成时间为准。Milestone 4 中 API Service 先记录 `received_at`，Claim Service 在任务级事务锁内分配 `arrival_sequence` 并串行消费；后续多 API Service 副本若需要严格全局单调序号，可再把序号分配前移到共享原子源。

队列一期采用 Redis List 加单消费者模型：同一时间只有一个消费者执行验证码二次校验和抢活结果写入。队列项包含 attempt ID 和瞬时验证码参数；验证码原始参数只允许短期存在于队列 envelope，不写入 PostgreSQL、日志或任何查询响应。PostgreSQL 的职能名额唯一有效抢活结果约束仍作为最终兜底，避免进程重启、重复消费或补偿场景导致同一名额重复被抢到。

抢活 HTTP 请求入队后等待本次队列项消费完成再返回结果，因此一期不需要 WebSocket 或结果广播。若服务端等待超时，前端以抢活接口返回和后续任务列表刷新为准。

## 阿里云验证码

客户端使用验证码 2.0 Web/H5 V3 架构：

- 页面加载时配置 `AliyunCaptchaConfig.region` 和 `AliyunCaptchaConfig.prefix`。
- 动态加载 `https://o.alicdn.com/captcha-frontend/aliyunCaptcha/AliyunCaptcha.js`。
- 使用 `initAliyunCaptcha` 初始化验证码。
- 若服务端返回 `encrypted_scene_id`，初始化时同时传入 `EncryptedSceneId`，原始 `scene_id` 仅保留为兼容字段。
- 一期默认 `region = "cn"`，仍允许通过环境配置覆盖为 `sgp`。
- 验证场景在阿里云控制台配置为拼图验证。
- 验证成功回调返回的 `captcha_verify_param` 必须原样传给服务端，不在前端或服务端改写。

服务端使用验证码 2.0 `VerifyIntelligentCaptcha`：

- 中国内地 region 使用 `captcha.cn-shanghai.aliyuncs.com` 或双栈 endpoint，一期默认 endpoint 为 `captcha.cn-shanghai.aliyuncs.com`。
- 新加坡 region 使用 `captcha.ap-southeast-1.aliyuncs.com` 或双栈 endpoint。
- 服务端请求传入 `CaptchaVerifyParam`。
- 多场景时同时传入服务端配置的 `SceneId`，避免前端场景被篡改。
- 使用 RAM 用户 AccessKey，不使用主账号 AccessKey。
- 只有 `Body.Success == true` 且 `Body.Result.VerifyResult == true` 时视为验证码通过。
- 同一个 `captcha_verify_param` 不做服务端重试，避免验证码重复提交类失败；SDK 异常或阿里云拒绝统一判定为 `captcha_failed`，用户需重新完成验证码。
- 审计只保存 RequestId、Code、VerifyCode、CertifyID 和脱敏排障摘要，不保存验证码原始参数。

Milestone 5 支持 V3 加密模式。Claim Service 使用 `Captcha:EKey` 生成 `encrypted_scene_id`：明文为 `sceneId&unixSeconds&ttlSeconds`，使用 AES-256-CBC + PKCS7 和随机 16 字节 IV 加密，接口返回 Base64(`IV + ciphertext`) 及过期时间。`Captcha:EKey`、RAM AccessKey、AccessKey Secret 不写入数据库、日志或前端响应。

配置项：

| 配置 | 说明 |
|---|---|
| `Captcha:Provider` | 固定为 `aliyun`。 |
| `Captcha:VerifierProvider` | 服务端验签实现，Milestone 4 为 `m4-stub`，Milestone 5 切换到真实阿里云 verifier。 |
| `Captcha:Region` | `cn` 或 `sgp`，一期默认 `cn`。 |
| `Captcha:Prefix` | 客户端身份标。 |
| `Captcha:SceneId` | 拼图验证场景 ID。 |
| `Captcha:Endpoint` | 服务端验签 endpoint，一期默认 `captcha.cn-shanghai.aliyuncs.com`。 |
| `Captcha:AccessKeyId` | RAM 用户 AccessKey ID。 |
| `Captcha:AccessKeySecret` | RAM 用户 AccessKey Secret。 |
| `Captcha:RequestTimeout` | 服务端验签超时。 |
| `Captcha:EKey` | 阿里云 V3 加密模式 ekey，仅用于生成 `encrypted_scene_id`。 |
| `Captcha:EncryptedSceneIdTtlSeconds` | `encrypted_scene_id` 有效期秒数，默认 300。 |

本地和默认自动化测试继续使用 `Captcha:VerifierProvider = m4-stub`，以避免 CI 依赖真实云调用。生产环境设置 `Captcha:VerifierProvider = aliyun`，并通过环境变量注入 RAM AccessKey、AccessKey Secret 和 V3 ekey。真实阿里云 smoke 仅在显式提供环境变量和有效 `captcha_verify_param` 时手动执行。

## 状态刷新

一期不提供结果广播。前端通过以下方式保持状态可用：

- 抢活请求返回成功、未抢到、未解锁、验证码失败等结果。
- 任务大厅定时刷新任务列表。
- 用户从倒计时切换到可抢状态时重新读取服务端任务状态。
- 页面刷新后以任务列表接口返回的抢活结果为准。
- 抢活结果展示抢到用户的昵称。
- 当前用户可通过“我的抢活结果”接口查看自己已抢到的任务和职能。
- 所有用户可通过“抢活记录”接口查看同租户所有任务的抢活尝试记录。

## 审计

`claim_attempts` 应至少记录：

- 任务、租户、用户、职能志愿列表。
- 请求到达时间、到达序号、判定时间。
- 结果：成功、未抢到、未解锁、验证码失败、任务取消、权限失败等。
- 阿里云验证码 RequestId、Code、VerifyCode、CertifyID 和请求 trace ID。
- 管理员审计需要的完整客户端 IP。
- 必要的客户端环境摘要。

管理员后台日志以服务端记录为准。日志中不得记录验证码原始 token、AccessKey、完整 Authorization Header 或其他敏感凭据。

任务级失败没有逐项尝试职能时，`claim_attempt_choices.result` 使用 `not_evaluated`，用于区分“尚未消费的 pending”和“已判定但没有进入志愿逐项比较”的状态。

### 抢活记录查询权限

同租户所有用户都可以查看所有任务的抢活尝试记录，包含普通任务和 Demo 任务，用于公开复盘到达顺序、志愿顺序和判定结果。普通用户可见字段包含任务、用户昵称、职能志愿、请求到达时间、到达序号、判定时间、最终结果和命中职能，不返回完整客户端 IP。

管理员审计视图可以额外展示完整客户端 IP、trace ID、阿里云验证码 RequestId、Code、VerifyCode、CertifyID 和必要的排障摘要。验证码原始参数、AccessKey、Authorization Header 和原始敏感请求体不得通过任何前端接口返回。

## 待确认

- 职能展示名一期固定使用“翻译（合意）/ 校对 / 时轴 / 轴校 / 嵌字”。
- 任务字段一期保持简单，暂不结构化区分歌曲、直播、曲名、难度、歌词来源等信息。
- 字数是纯展示字段，还是要参与筛选、排序或统计。
- DDL 是否只是展示，还是要支持逾期提醒。
