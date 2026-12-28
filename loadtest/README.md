# 压力测试工具

在一台机器上启动 1 个 master、若干个 worker 和一个接收回调的 HTTP 服务，让大量任务按计划到点，然后统计每次运行晚了多少、有没有丢失或重复，以及各进程和数据库用了多少 CPU 与内存。

- 测什么、怎么判定：[压力测试方案](../docs/4-压力测试方案.md)
- 测出来的结果：[压力测试报告](../docs/4-压力测试报告.md)

## 准备

1. 安装 .NET 10 SDK。
2. 准备一个**专用**的数据库，名称必须包含 `loadtest`（Oracle 是用户名包含）。

   > ⚠️ 每个场景开始前都会清空库里的任务、记录和日志。名称不含 `loadtest` 时工具会拒绝运行。

3. 设置连接，与 master、worker 的配置相同：

   ```powershell
   $env:DbConnector__Provider = "mysql"      # mysql / postgresql / sqlserver / oracle
   $env:DbConnector__ConnectionString = "Server=127.0.0.1;Port=3306;Database=schedule_master_loadtest;User ID=...;Password=..."
   ```

   MySQL、PostgreSQL、SQL Server 的库可以由 master 自动建表。MySQL 账号能读 `performance_schema` 时，结果里还会有最耗时的 SQL。

## 一键运行

```powershell
./loadtest/run.ps1 -Suite quick
```

| 测试组 | 内容 | 大约用时 |
|---|---|---|
| `quick` | 4 个代表性场景 | 5 分钟 |
| `scheduled` | 定时任务：阶梯加压、同时到点、多节点、慢任务、程序集任务 | 20 分钟 |
| `delayed` | 延时任务：阶梯加压、积压、慢回调、大量未到期存量 | 20 分钟 |
| `other` | 用接口创建延时任务、节点加载大量任务 | 10 分钟 |
| `soak` | 定时加延时混合负载，持续 10 分钟 | 11 分钟 |
| `full` | 以上全部（`quick` 除外） | 1 小时 |

其他参数：

- `-DbPid <进程号>` 或 `-DbContainer <容器名>`：同时记录数据库的 CPU 和内存。
- `-Results <目录>`：结果目录，默认 `loadtest/results/<时间>`。
- `-SkipBuild`：使用上一次发布的程序。

每个场景保存一个 JSON，最后生成 `summary.md`。

## 单独运行一个场景

`run.ps1` 运行过一次后，可以直接用它发布的工具：

```powershell
dotnet loadtest/published/tool/loadtest.dll run --rate 200 --workers 2 --name my-test --published loadtest/published --work loadtest/work --results loadtest/results/my
```

`run`：定时任务和延时任务，可以同时使用

| 参数 | 默认 | 含义 |
|---|---|---|
| `--rate` | 0 | 每秒到点的定时任务数 |
| `--interval` | 5 | 每个定时任务几秒运行一次；任务数 = `rate × interval` |
| `--burst` | 0 | 同一秒到点的定时任务数（代替 `--rate`） |
| `--kind` | http | `http` 或 `assembly` |
| `--ms` | 0 | 每次回调处理多少毫秒 |
| `--delayed-rate` | 0 | 每秒到期的延时任务数 |
| `--backlog` | 0 | 同时到期的延时任务数（代替 `--delayed-rate`） |
| `--pending` | 0 | 库里另有多少未到期的延时任务 |
| `--delayed-ms` | 同 `--ms` | 延时任务每次回调处理多少毫秒 |
| `--seconds` | 40 | 加压多少秒；达到 300 时另外记录内存趋势 |
| `--drain` | 60 | 加压结束后最多再等多少秒 |

`capacity`：加载但不运行，参数 `--tasks`、`--kind`、`--seconds`。

`create`：用开放接口创建延时任务，参数 `--concurrency`、`--seconds`。

通用参数：`--workers`（节点数）、`--threads`（每个节点的 `MaxConcurrency`，默认 20）、`--assign`（每个任务分配给几个节点，默认全部）、`--port`（默认 32000，worker 从 32001 开始，回调服务是 32050）。

## 注意

- 场景必须一个接一个地跑，同时跑会互相影响。
- 关注结果里的 `disk sync`：安全写入 4 KB 需要的毫秒数，也就是数据库每次提交要等的时间。它在同一台机器上也可能突然变化几倍，**只有它接近时结果才能互相比较**。
- 可用内存低于 1.2 GB，或 CPU 占满 15 秒时，工具会自动停止。
