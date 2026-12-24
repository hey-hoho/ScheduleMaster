# 更新日志

[English](CHANGELOG.md) | 简体中文

本文记录 ScheduleMasterCore 各版本的重要改动，格式参考 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)。

## [3.0.0] - 未发布

这个版本把平台升级到 .NET 10，修复了长期存在的程序包更新和任务锁问题，并增加了 Cron 生成器和日志自动清理。它也包含 2.2 之后合并到 master 分支的改动：升级到 .NET 6、支持 Oracle（#84）以及依赖更新。

### 升级说明

- master 和 worker 需要 .NET 10 运行时，Docker 镜像基于 `mcr.microsoft.com/dotnet/aspnet:10.0`。
- `Hos.ScheduleMaster.Base` 的目标框架是 `net10.0`，引用它的插件项目也必须改为 .NET 10。
- MySQL 改用官方的 `MySql.EntityFrameworkCore`，不再使用 Pomelo。现有连接字符串中的 `SslMode=None` 仍然可用，等同于 `SslMode=Disabled`。
- Oracle 需要 19c 或更高版本，并把 `DbConnector:Version` 设为主版本号（`19`、`21` 或 `23`）。
- 在 .NET 10 容器中，worker 监听 8080 端口，所以宿主机端口要映射到 8080，不再是 80。
- worker 的接口会拒绝没有携带访问密钥的请求。密钥由 worker 写在 `servernodes` 表中自己的那一行。
- 旧版本的 worker 不能和这个版本一起工作，所有节点要同时升级。
- worker 总是自动注册。`SMCORE_AUTOR=false` 现在表示新 worker 先保持空闲，等管理员在控制台启用；它和其他 worker 一样需要自己的 `NodeSetting`。`SMCORE_WORKEROF` 不再使用。
- `IdentityName` 相同的两个 worker 不会再同时运行：后启动的会等到先启动的停止。
- 设为休息的 worker 重启后仍保持空闲。`NodeSetting:Priority` 中的权重只是初始值，以后请在控制台修改。
- 配置项 `System_WorkerUnHealthTimes` 不再使用，由 worker 的 `NodeLease:LeaseSeconds`（默认 30）决定多久算离线。
- master 启动时会给现有数据库补上新的配置项。升级的数据库会保留全部系统日志；要像新安装的那样自动删除 90 天前的日志，请设置 `System_LogRetentionDays`。
- HTTP 任务的响应状态码不是 2xx 时，现在记为失败：会给监护人发告警邮件，也不会触发后置任务。请确认你的任务地址在成功时不会返回其他状态码。
- `servernodes`、`schedules`、`schedulelocks`、`scheduledelayeds` 和 `scheduletraces` 增加了字段，`systemusers` 增加了一个字段并加长了一个字段，另外还有新的索引。启动 3.0.0 之前，请停止 master 和所有 worker，并执行 `db/upgrade/` 中对应数据库的脚本。没有执行时，master 和 worker 会拒绝启动，并提示要执行哪个脚本。
- 发布 master 需要 Node.js 22 或更高版本，因为发布时会构建 Web 控制台；用 `-p:BuildFrontend=false` 可以发布在别处构建好的控制台。运行已发布的 master 不需要 Node.js。
- .NET 解决方案从 `src/` 移到了 `backend/`，SQL 脚本从 `src/db/` 移到了 `db/`。

### 新增

- 全新的 Web 控制台，用 Vue 3 编写，代码在 `frontend/` 中。它取代了所有旧页面，也可以在手机上使用。仪表盘列出需要处理的事和今天要运行的任务；任务的运行日志显示每次运行的结果、用时和错误；列表的筛选条件保存在地址中，旧页面的地址会跳转到新页面。
- 修改自己密码的页面。开放 API 的调用也用这个密码签名，所以使用该账号的程序要改用新密码。
- worker 的主页，显示它是否已连接、正在运行和已加载多少任务、运行了多久。主页不需要登录，所以不显示地址和任务名称。
- 控制台的端到端测试，对真实的 master 和两个 worker 运行。
- 创建和编辑任务页面上的 Cron 表达式生成器，提供常用选项，可以解析已有的表达式，并预览接下来的运行时间；保存任务时会拒绝无效的表达式（#76）。
- 自动清理旧的系统日志和运行记录，用 `System_LogRetentionDays`（默认 90）和 `System_TraceRetentionDays`（默认 0）设置保留天数，0 表示全部保留（#66）。
- worker 通过数据库中的租约占用自己的名称，并用心跳续约。worker 崩溃、重启或断网后会自动恢复，不需要人工连接（#69）；和数据库断开的 worker 会先停止触发任务，之后其他进程才能接管它的名称。
- worker 每 10 秒把自己的任务和数据库对照一次。停止、暂停、恢复、编辑和启动任务不会再因为某个 worker 没有响应而失败，它会自己跟上；启动任务时，控制台会列出稍后才加载它的节点。
- worker 的 `/health/ready` 接口，只在已注册时返回 200，用于就绪检查。
- 支持 Oracle，以及 `DbConnector:Version` 配置项（#84）。
- 每条运行记录都标明由谁触发：定时、某个用户手动运行，或者前置任务。任务详情页列出会触发它的任务。升级之前的运行没有这项记录。
- 邮件设置页面上可以发送测试邮件。它使用表单中的当前内容，不需要先保存；失败时会说明原因：连不上服务器、账号或密码错误，或者服务器拒收邮件。
- 防止任务同时在两个 worker 上运行的锁，除了数据库，也可以改用 Redis，在 worker 的 `appsettings.json` 中用 `LockSetting:Provider`（`default` 或 `redis`）选择。任务运行期间会给 Redis 锁续期，worker 崩溃后锁会自动过期。
- `docker-compose.yml`，用一条命令从源码构建镜像，并启动 MySQL、一个 master 和一个自动注册的 worker。
- 英文版 README，中文版改名为 README_CN.md；以及本文，更新日志的中文版。
- 单元测试，覆盖各项服务，worker 的任务锁、运行记录、延时任务和接口校验，以及公共工具类。测试使用内存中的 SQLite，不需要数据库服务器；Redis 锁的测试使用 `SM_TEST_REDIS` 指定的 Redis（默认 `localhost:6379`），它没有运行时会跳过这些测试。

### 变更

- 延时任务改为从数据库执行，不再放在 worker 内存的队列中。每个 worker 每秒领取一次到期的任务，所以任务的下一次尝试可以由分配给它的任何一个 worker 执行；某个 worker 在回调期间崩溃时，三分钟后由另一个 worker 重新回调。因此接收方要能处理重复的回调。100 秒没有响应的回调记为失败。
- 为单个任务的日志和运行记录、以及到期的延时任务增加了索引，数据量很大时也能快速查到。
- master 用静态文件提供控制台，并在 `/console-api` 下用 JSON 响应它的请求；Razor 页面、jQuery 和主题皮肤已移除。`/api` 下的开放 API 没有变化。
- 升级到 .NET 10、EF Core 10、Quartz 3.22、Npgsql 10 和 Oracle.EntityFrameworkCore 10.23（此前已在 #84 中从 .NET Core 3.1 升级到 .NET 6）。
- MailKit 更新到 4.16.0，Newtonsoft.Json 更新到 13.0.4。
- worker 只在任务程序包有变化时才下载，先解压到临时目录再整体替换，所以程序包中已删除的文件不会残留。
- 任务锁、运行记录和日志清理的 SQL 由 EF Core 按数据库类型生成，不再手写。
- 任务无法启动或恢复时，提示信息会说明原因和所在节点。正在运行但无法加载的任务（例如节点重启后）会在 10 秒后重试，之后间隔越来越长，而不是不再尝试。
- "立即运行"在第一个节点连不上时，会改用其他节点。
- 同一任务重叠运行时，记录为互斥取消并写入警告日志，不再报告为成功。
- 代码注释和面向开发者的信息改为英文，页面和面向用户的信息仍是中文。

### 修复

- 更新任务程序包后，worker 要重启才会使用新的程序包（#83、#59）。
- worker 在运行任务时崩溃会留下任务锁，这个任务再也不会运行（#50）。
- 任务日志和系统日志队列不是线程安全的，而且一次数据库错误就会让日志永久停止写入（#57）。
- 在 Oracle 上，worker 始终拿不到任务锁，任务从不运行。
- 在 PostgreSQL 上，本地时间被映射为 `timestamp with time zone`，导致 master 无法启动。
- worker 校验接口密钥时会放行空密钥，还会把收到的密钥写进日志。
- 系统日志列表只能看到最近 600 条，记录较少时还会出现空白页。
- 任务列表同时按用户和 worker 筛选时，忽略了 worker 条件。
- 选择 worker 时，如果需要用权重为 0 的 worker 凑足数量，选择过程永远不会结束。
- 延时任务的详情页遇到不存在的 id 时，显示一个空任务，而不是"未找到"。
- AES 解密会截断较长的字符串。
- worker 的配置刷新如果早于程序启动完成，可能会失败。
- HTTP 任务和延时任务的回调实际已经成功，但响应中没有 `Content-Type` 时被记为失败。
- 在 MySQL 和 Oracle 上，如果任务运行时数据库连接失去响应，这个任务在 worker 重启前再也不会运行。现在每次数据库调用都会结束，最多 40 秒，除非连接字符串中设置了更长的超时。
- 任务运行没有出错，只是结果没能保存时，被报告为失败。
- 没有开始时间的一次性任务，在 master 或 worker 每次重启后都会再运行一次。
- 手动运行任务会清空它的下次运行时间。
- 延时任务已经作废，或者已经手动回调后，没有收到通知的 worker 仍可能再次回调。
- 恰好在整分钟时启动的任务，可能又被从 worker 中移除，而控制台显示它在运行。
- 服务器返回 404 或 500 等错误时，HTTP 任务仍被记为成功。
- worker 重启后，延时任务会重新等待整个延时；使用绝对时间时，停机期间到期的任务永远不会执行。现在只等待剩余的时间，已经过期的会立即执行。
- 在回调期间作废的延时任务，可能重新变为有效。
- 后置任务没有分配给运行前一个任务的节点时，会被直接跳过，也没有提示。现在它会在自己的某个节点上运行；没有节点能运行它时，会写入警告日志。
- 各个 worker 的时钟相差超过一秒时，同一次计划的运行可能在多个 worker 上执行；为了避免这种情况，很短的任务还会多占用线程一秒。现在每次运行的计划时间都记录在数据库中，使用 Redis 锁时也一样。
- 有结束时间的一次性任务，可能在一分钟后再运行一次。
- 同时添加很多延时任务时，任务可能丢失或延误。
- 已删除的用户仍会收到他们以前监护的任务的告警邮件。
- 在 Oracle 上，安装后创建第一个用户会失败；消息或堆栈超过 2000 个字符的日志会丢失，同时写入的其他日志也一起丢失。现在过长的内容会被截短。

### 安全

- 密码改为保存加盐的 PBKDF2 哈希，不再是简单的 MD5。master 启动时会替换旧的哈希，所以用户的密码和 API 客户端的密钥都不变，但所有人都要重新登录控制台。API 客户端发送的用户名，大小写必须和控制台中的一致。
- 上传和下载任务程序包时会校验文件名，并且只接受 `.zip` 文件。

## [2.2] - 2020-10-18

### 新增

- 支持 SQL Server 和 PostgreSQL，并自动创建数据表。
- 可以设置每个 worker 的最大并发数（#38）。

### 变更

- `Hos.ScheduleMaster.Base` 的目标框架改为 netstandard2.0，所以任务插件也可以用 .NET Framework 开发。
- 改进了运行统计。

### 修复

- #28、#31、#32、#33 和 #39。
- 在 SQL Server 上获取当前时间的问题。
- 数据库锁的上下文已被提前释放，导致锁释放失败。

## [2.1] - 2020-05-21

### 新增

- HTTP 任务。
- 延时任务。
- 通过配置文件启动 master 和 worker。
- 编辑节点。

### 变更

- HTTP 调用改用 `IHttpClientFactory`。

## [1.0] - 2020-01-14

第一个版本：用 master 管理程序集任务，用 worker 运行任务，使用 MySQL 数据库。

[3.0.0]: https://github.com/hey-hoho/ScheduleMasterCore/compare/v2.2...v3.0.0
[2.2]: https://github.com/hey-hoho/ScheduleMasterCore/compare/v2.1...v2.2
[2.1]: https://github.com/hey-hoho/ScheduleMasterCore/compare/v1.0...v2.1
[1.0]: https://github.com/hey-hoho/ScheduleMasterCore/releases/tag/v1.0
