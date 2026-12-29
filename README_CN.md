<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="frontend/src/assets/logo-white.png">
  <img src="docs/images/logo.png" alt="ScheduleMaster" height="72">
</picture>

**基于 .NET 的分布式任务调度系统，自带 Web 控制台，支持 HTTP 任务、插件任务和延时回调。**

[![CI](https://github.com/hey-hoho/ScheduleMasterCore/actions/workflows/dotnet-core.yml/badge.svg)](https://github.com/hey-hoho/ScheduleMasterCore/actions/workflows/dotnet-core.yml)
[![NuGet](https://img.shields.io/nuget/v/ScheduleMaster)](https://www.nuget.org/packages/ScheduleMaster)
[![Downloads](https://img.shields.io/nuget/dt/ScheduleMaster)](https://www.nuget.org/packages/ScheduleMaster)
[![License](https://img.shields.io/github/license/hey-hoho/ScheduleMasterCore)](LICENSE)
[![Stars](https://img.shields.io/github/stars/hey-hoho/ScheduleMasterCore)](https://github.com/hey-hoho/ScheduleMasterCore/stargazers)

[English](README.md) | 简体中文

[快速开始](#快速开始) · [文档](#文档) · [更新日志](CHANGELOG_CN.md) · [反馈问题](https://github.com/hey-hoho/ScheduleMasterCore/issues)

</div>

![仪表盘](docs/images/dashboard.png)

## ScheduleMaster 是什么

ScheduleMaster 在一台或多台机器上按时运行你的任务，并记录每一次运行的情况。你可以在 Web 控制台或通过 REST API 管理任务：**master** 负责管理，**worker** 负责按时执行。

任务有三种：

- **HTTP 任务**：按 Cron 周期或一次性调用任意服务，不限语言。
- **.NET 插件任务**：把写好的类打包成 zip 上传，在 worker 中运行。
- **延时任务**：到指定时间回调你的接口，例如订单 30 分钟未支付时自动取消。

运行它只需要 .NET 10 和一个常见的数据库：MySQL、SQL Server、PostgreSQL 或 Oracle。

## 主要特性

**任务调度**

- 支持 Cron 周期任务和一次性任务，Cron 生成器可以预览接下来的运行时间
- 随时启动、停止、暂停、恢复、编辑任务，或立即运行一次
- 任务依赖：任务完成后触发后置任务，并把结果传过去
- 延时任务保存在数据库中，重启不丢失，失败后按配置重试

**稳定可靠**

- 通过任务锁保证每次计划运行只在一个 worker 上执行，锁可以放在数据库或 Redis 中
- worker 自动注册并发送心跳，崩溃、重启或断网后会自动重新加入并加载任务
- 没能及时开始的运行会记录为“错过”，并写明原因
- 运行失败时给任务的监护人发送告警邮件

**运维管理**

- Web 控制台适配电脑和手机，提供仪表盘、统计，以及每次运行的日志和结果
- 自动清理过期的日志和运行记录
- 提供用于就绪探针的健康检查接口、Docker 镜像和 Docker Compose 配置
- 支持 Windows 和 Linux

**开发接入**

- 开发插件只需引用一个 NuGet 包、实现一个方法，每个任务的代码在独立的 `AssemblyLoadContext` 中加载
- 更新插件后不需要重启 worker
- 支持自定义参数，以及修改后自动重新加载的配置文件
- 提供 REST API，业务系统可以自行创建和控制任务

## 系统架构

```mermaid
flowchart LR
    browser([Web 控制台]) --> master
    systems([业务系统]) -- REST API --> master
    subgraph cluster [ScheduleMaster]
        master[Master]
        worker1[Worker 1]
        worker2[Worker 2]
        workern[Worker N]
        master -- HTTP --> worker1 & worker2 & workern
    end
    master --> db[(数据库)]
    worker1 & worker2 & workern --> db
    worker1 & worker2 & workern -. 可选的任务锁 .-> redis[(Redis)]
    worker1 & worker2 & workern -- 执行 --> tasks([HTTP 服务和插件])
```

| 组成 | 作用 |
| --- | --- |
| **Master** | Web 控制台和 REST API，管理任务、节点和用户，保存插件程序包 |
| **Worker** | 调度并执行分配给它的任务，可以按需增加 |
| **数据库** | 保存任务、节点、日志和运行记录，master 和所有 worker 使用同一个 |
| **Redis** | 可选，代替数据库保存任务锁 |

技术栈：ASP.NET Core 10、Entity Framework Core 10、Quartz.NET、Vue 3、TypeScript。

## 快速开始

使用 [Docker Compose](https://docs.docker.com/compose/)，一条命令就能启动 MySQL、一个 master 和一个 worker。镜像从源码构建，首次启动需要几分钟。

```shell
git clone https://github.com/hey-hoho/ScheduleMasterCore.git
cd ScheduleMasterCore
docker compose up -d --build
```

1. 打开 <http://localhost:30000>，用 `admin` 和密码 `111111` 登录，然后按提示设置新密码。
2. 打开**节点管理**，master 和 `worker1` 应该都在线。
3. 打开**任务列表**，创建第一个任务，例如调用自己某个服务的 HTTP 任务。

在 `.env` 文件中设置 `MYSQL_ROOT_PASSWORD` 或 `MASTER_PORT`，可以修改数据库密码或控制台端口。`docker compose down` 停止所有容器；加上 `-v` 会同时**删除数据库和程序包**。

要增加 worker，复制 `docker-compose.yml` 中的 `worker` 服务，并把 `NodeSetting__IdentityName` 和 `NodeSetting__IP` 改成它自己的名称。

## 使用方法

### 编写插件任务

在 .NET 10 类库中引用 NuGet 包：

```shell
dotnet add package ScheduleMaster
```

继承 `TaskBase` 并实现 `Run`：

```csharp
using Hos.ScheduleMaster.Base;

namespace MyCompany.Jobs;

public class DailyReport : TaskBase
{
    public override void Run(TaskContext context)
    {
        var region = context.GetArgument<string>("region");
        context.WriteLog($"正在生成 {region} 的报表");

        // 后置任务可以用 context.PreviousResult 取得
        context.Result = new { region, rows = 42 };
    }
}
```

编译后把输出文件打包成 zip，**不要包含** `Hos.ScheduleMaster.Base.dll`。zip 必须以程序集名称命名，这里是 `MyCompany.Jobs.zip`。然后在控制台创建任务时上传。更多示例见 [`Hos.ScheduleMaster.Demo`](backend/Hos.ScheduleMaster.Demo)，包括自定义参数、配置文件、任务依赖、取消任务和依赖注入。

### 通过 API 创建任务

每个请求都要带上用户名和密钥，密钥是 `md5(用户名 + md5(密码) + 用户名)`，使用小写。下面的例子创建一个延时任务，30 分钟后回调你的服务：

```bash
USER_NAME=api-user
PASSWORD=your-password
md5() { printf %s "$1" | md5sum | cut -d' ' -f1; }

curl http://localhost:30000/api/DelayTask/Create \
  -H "ms_auth_user: $USER_NAME" \
  -H "ms_auth_secret: $(md5 "$USER_NAME$(md5 "$PASSWORD")$USER_NAME")" \
  --data-urlencode "SourceApp=shop" \
  --data-urlencode "Topic=cancel-unpaid-order" \
  --data-urlencode "ContentKey=SO-10001" \
  --data-urlencode "DelayTimeSpan=1800" \
  --data-urlencode "DelayAbsoluteTime=$(date -d '+30 minutes' '+%Y-%m-%d %H:%M:%S')" \
  --data-urlencode "NotifyUrl=http://shop.example.com/orders/cancel" \
  --data-urlencode "NotifyDataType=application/json" \
  --data-urlencode 'NotifyBody={"orderNo":"SO-10001"}' \
  --data-urlencode "Executors=worker1"
```

同一个任务可能回调多次，例如失败重试时，所以你的接口必须做好幂等处理。全部字段和其他类型任务的创建方法见 [API 接入文档](docs/2-使用API接入任务.md)。

## 部署

### 环境要求

| | 版本 |
| --- | --- |
| 运行 | ASP.NET Core Runtime 10 |
| 构建 | .NET SDK 10；构建 Web 控制台需要 Node.js 22 或更高版本 |
| 数据库（任选一种） | MySQL 8.0+、SQL Server、PostgreSQL、Oracle 19c+ |
| 可选 | Redis、Docker |

### 发布和运行

1. 发布两个程序。也可以使用脚本 `publish.ps1`（Windows，发布到 `d:/sm-publish`）或 `publish.sh`（Linux，发布到 `/home/sm-publish`）。

   ```shell
   dotnet publish backend/Hos.ScheduleMaster.Web -c Release -o publish/master
   dotnet publish backend/Hos.ScheduleMaster.QuartzHost -c Release -o publish/worker1
   ```

2. 修改两个目录中的 `appsettings.json`：`DbConnector` 指向同一个数据库，`NodeSetting:IP` 和 `NodeSetting:Port` 设为其他节点访问本节点的地址。

3. 启动 master。**首次启动会自动创建数据表和 `admin` 用户。**

   ```shell
   cd publish/master
   dotnet Hos.ScheduleMaster.Web.dll
   ```

4. 启动 worker。它会自动注册，并出现在控制台中。

   ```shell
   cd publish/worker1
   dotnet Hos.ScheduleMaster.QuartzHost.dll --urls http://*:30001
   ```

要增加 worker，先把发布目录复制一份（每个 worker 会把程序包解压到自己的 `wwwroot/plugins` 中），再用不同的名称启动：

```shell
dotnet Hos.ScheduleMaster.QuartzHost.dll --urls http://*:30002 --identity=worker2 --port=30002
```

<details>
<summary><b>在 Docker 中运行发布后的程序</b></summary>

容器中的 `localhost` 是容器自己，所以连接字符串要使用宿主机的 IP，在 Docker Desktop 中也可以用 `host.docker.internal`。

```shell
# 在 master 的发布目录中
docker build -t ms_master .
docker run -d -p 30000:30000 --name mymaster ms_master --ip=<宿主机 IP>

# 在 worker 的发布目录中，程序在容器内监听 8080 端口
docker build -t ms_worker .
docker run -d -p 30001:8080 --name myworker1 ms_worker --identity=docker-worker1 --ip=<宿主机 IP> --port=30001
docker run -d -p 30002:8080 --name myworker2 ms_worker --identity=docker-worker2 --ip=<宿主机 IP> --port=30002
```

停止 worker 时，它会等正在运行的任务结束，但 Docker 默认 10 秒后强制结束。可以用 `docker stop -t <秒数>` 延长等待时间。

</details>

### 用于生产环境之前

- 在 master 前面部署启用 HTTPS 的反向代理，否则 API 密钥和密码会以明文传输。
- 只允许 master 访问 worker，只允许各节点访问数据库和 Redis。
- 为每个调用 API 的系统创建单独的用户。所有用户在控制台中的权限相同。
- 保持所有服务器的时钟同步。
- 用 worker 的 `/health/ready` 作为就绪探针，并使用固定的 worker 名称，例如在 Kubernetes 中使用 StatefulSet。

## 配置

配置保存在 `appsettings.json` 中，可以用环境变量覆盖，层级之间用两个下划线分隔，例如 `DbConnector__ConnectionString`。

| 配置项 | 默认值 | 说明 |
| --- | --- | --- |
| `DbConnector:Provider` | `mysql` | `mysql`、`sqlserver`、`postgresql` 或 `oracle` |
| `DbConnector:ConnectionString` | | 连接字符串，文件的注释中有各数据库的示例 |
| `DbConnector:Version` | | 仅用于 Oracle：主版本号 `19`、`21` 或 `23` |
| `AppSettings:AdminDefaultPwd` | `111111` | master：重置用户密码时使用的密码 |
| `NodeSetting:MaxConcurrency` | `20` | worker：同时运行的任务数 |
| `NodeSetting:MaxLateSeconds` | `60` | worker：到时间的任务最多等空闲线程多少秒，超过就记录为“错过” |
| `NodeSetting:MaxDelayedCallbacks` | `100` | worker：同时进行的延时任务回调数 |
| `NodeLease:LeaseSeconds` | `30` | worker：多久没有心跳算离线 |
| `LockSetting:Provider` | `default` | worker：任务锁的位置，`default` 是数据库，`redis` 是 Redis。所有 worker 必须相同 |
| `LockSetting:Redis:ConnectionString` | `localhost:6379` | worker：Redis 地址，例如 `redis:6379,password=xxx` |
| `LockSetting:Redis:ExpirySeconds` | `30` | worker：崩溃的 worker 留下的锁多久后失效。运行中的任务会自动续期 |

使用 Redis 锁时，如果连不上 Redis，worker 不会运行任务，并在任务日志中写入警告。

<details>
<summary><b>命令行参数</b></summary>

命令行参数会覆盖 `NodeSetting`，这样一份发布文件或一个镜像就能启动多个节点：

| 参数 | 说明 |
| --- | --- |
| `--identity=<名称>` | 节点名称，每个节点必须不同 |
| `--ip=<地址>` | 其他节点访问本节点的地址 |
| `--port=<端口>` | 其他节点访问本节点的端口，在容器中是宿主机上的端口 |
| `--protocol=http` | 访问协议 |
| `--priority=<数字>` | worker 的初始权重，注册后在控制台修改 |
| `--maxc=<数字>` | worker 的 `MaxConcurrency` |
| `--autor=false` | 新 worker 先保持空闲，等管理员在控制台启用，也可以设置环境变量 `SMCORE_AUTOR=false` |

worker 的监听地址用 .NET 的 `--urls` 参数设置。

</details>

邮件服务器、日志保留天数、重试和超时在控制台的**系统设置**中修改。

## 性能

使用 MySQL，所有程序都在同一台机器上（Core Ultra 9 185H，32 GB 内存）的测试结果：

| 负载 | Worker 数 | 丢失 | p99 延迟 |
| --- | --: | --: | --: |
| 每秒 400 次定时 HTTP 任务 | 1 | 0 | 1.0 秒 |
| 每秒 500 次定时 HTTP 任务 | 2 | 0 | 0.9 秒 |
| 每秒 200 次延时回调 | 1 | 0 | 1.0 秒 |
| 每秒 300 次延时回调 | 2 | 0 | 1.5 秒 |
| 每秒 100 次定时 + 50 次延时，持续 10 分钟 | 2 | 0 | 0.3 秒 / 1.0 秒 |

实际性能取决于硬件、数据库和任务用时。详细数据见[压力测试报告](docs/4-压力测试报告.md)，也可以用[压测工具](loadtest/README.md)测试自己的环境。

## 升级

> [!IMPORTANT]
> 3.0 版本修改了数据库结构，也不能和旧版本的 worker 一起工作。升级时请先备份数据库，停止 master 和**所有** worker，执行 [`db/upgrade/`](db/upgrade) 中对应数据库的脚本，再启动全部新版本程序。

升级前请先阅读[升级说明](CHANGELOG_CN.md)。引用了 `ScheduleMaster` 包的插件也要升级到 .NET 10。

## 界面截图

<details>
<summary><b>展开截图</b></summary>

| | |
| --- | --- |
| ![任务列表](docs/images/tasks.png)<br>任务列表 | ![创建任务](docs/images/task-form.png)<br>创建任务 |
| ![任务的运行日志](docs/images/task-log.png)<br>任务的运行日志 | ![延时任务](docs/images/delayed.png)<br>延时任务 |
| ![节点管理](docs/images/nodes.png)<br>节点管理 | ![仪表盘](docs/images/dashboard.png)<br>仪表盘 |

</details>

## 文档

除了下面的文档，还可以查看 [Wiki](https://github.com/hey-hoho/ScheduleMasterCore/wiki) 和作者的[博客系列文章](https://www.cnblogs.com/hohoa/category/1628282.html)。

| 主题 | 文档 |
| --- | --- |
| 部署 | [部署方式介绍](docs/1-部署方式介绍.md) · [配置文件启动](docs/1-配置文件启动.md) · [动态参数启动](docs/1-动态参数启动.md) |
| 使用 | [编写业务代码](docs/2-编写业务代码.md) · [使用 API 接入任务](docs/2-使用API接入任务.md) · [延时任务](docs/2-延时任务.md) · [参数配置](docs/2-参数配置.md) |
| 原理 | [节点注册流程](docs/3-节点注册流程.md) · [节点生命周期设计](docs/3-节点生命周期设计.md) |
| 性能 | [压力测试方案](docs/4-压力测试方案.md) · [压力测试报告](docs/4-压力测试报告.md) |

## 路线图

- [ ] 任务失败自动重试
- [ ] 任务分组管理
- [ ] 多个任务共用一个计划
- [ ] 任务监控和资源监控
- [ ] 更精细的用户权限
- [ ] 更完善的报表统计
- [ ] 接入 Redis 缓存

欢迎在 [issues](https://github.com/hey-hoho/ScheduleMasterCore/issues) 中提出想法或表达支持。

## 参与开发

```text
backend/    .NET 解决方案：master、worker、插件基础库、示例插件和单元测试
frontend/   Web 控制台（Vue 3）和端到端测试
db/         SQL 脚本
docs/       文档
loadtest/   压测工具
```

构建并测试后端：

```shell
dotnet build backend/ScheduleMasterCore.sln
dotnet test backend/Hos.ScheduleMaster.xUnitTest
```

用 `dotnet run` 或从 IDE 启动的 master 不带页面。请同时启动控制台的开发服务器，然后打开 <http://localhost:5173>：

```shell
cd frontend
npm ci
npm run dev
```

如果 master 不在 `http://localhost:30000`，用环境变量 `SM_MASTER` 指定它的地址。`npm test` 运行单元测试，`npm run build` 检查类型并构建页面，`npm run e2e` 运行[端到端测试](frontend/e2e/README.md)。

<details>
<summary><b>单独构建或部署控制台</b></summary>

发布 master 时会自动构建控制台，并放进 `wwwroot`。

- 要在没有 Node.js 的机器上发布，先在别处构建好 `frontend/dist` 并复制过来，再给 `dotnet publish` 加上 `-p:BuildFrontend=false`。
- 要用 nginx 等 Web 服务器提供页面，把 `frontend/dist` 作为站点目录，找不到文件时返回 `index.html`，并把 `/console-api`、`/api` 和 `/static` 转发到 master。

</details>

## 贡献

欢迎任何形式的贡献。

1. 发现问题时，请提交 [issue](https://github.com/hey-hoho/ScheduleMasterCore/issues)，写明版本、数据库和重现步骤。较大的改动请先提 issue 讨论方案，再开始编写。
2. Fork 仓库并创建分支。
3. 为改动补充测试，并确认后端和控制台的测试都能通过。
4. 向 `master` 分支提交 pull request，说明改了什么、为什么改。

## 社区

- 提问和反馈：[GitHub issues](https://github.com/hey-hoho/ScheduleMasterCore/issues)
- QQ 群：824535095
- 正在使用 ScheduleMaster？欢迎在 [issue 24](https://github.com/hey-hoho/ScheduleMasterCore/issues/24) 中告诉我们。

## 赞赏

如果 ScheduleMaster 对你有帮助，欢迎赞赏支持，金额随意，请备注。

<details>
<summary><b>微信和支付宝</b></summary>

<img src="https://i.loli.net/2020/11/23/sfiVUxcbzX3CvO1.png" alt="微信" height="260"> <img src="https://i.loli.net/2020/11/23/3Lzrm6QURgnJVsA.png" alt="支付宝" height="260">

</details>

## 许可证

ScheduleMaster 使用 [Apache License 2.0](LICENSE) 许可证。
