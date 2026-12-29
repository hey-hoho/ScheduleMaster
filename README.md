<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="frontend/src/assets/logo-white.png">
  <img src="docs/images/logo.png" alt="ScheduleMaster" height="72">
</picture>

**A distributed job scheduler for .NET, with a web console, HTTP and plugin tasks, and delayed callbacks.**

[![CI](https://github.com/hey-hoho/ScheduleMasterCore/actions/workflows/dotnet-core.yml/badge.svg)](https://github.com/hey-hoho/ScheduleMasterCore/actions/workflows/dotnet-core.yml)
[![NuGet](https://img.shields.io/nuget/v/ScheduleMaster)](https://www.nuget.org/packages/ScheduleMaster)
[![Downloads](https://img.shields.io/nuget/dt/ScheduleMaster)](https://www.nuget.org/packages/ScheduleMaster)
[![License](https://img.shields.io/github/license/hey-hoho/ScheduleMasterCore)](LICENSE)
[![Stars](https://img.shields.io/github/stars/hey-hoho/ScheduleMasterCore)](https://github.com/hey-hoho/ScheduleMasterCore/stargazers)

English | [简体中文](README_CN.md)

[Quick start](#quick-start) · [Documentation](#documentation) · [Changelog](CHANGELOG.md) · [Report an issue](https://github.com/hey-hoho/ScheduleMasterCore/issues)

</div>

![Dashboard](docs/images/dashboard.png)

## What is ScheduleMaster?

ScheduleMaster runs your scheduled work on one or many machines and shows you what happened to every run. You manage tasks in a web console or through a REST API; a **master** keeps track of them, and **workers** run them on time.

A task can be:

- **An HTTP call** to any service, in any language, on a cron schedule or once.
- **A .NET plugin**: a class that you upload as a zip package and that runs inside the worker.
- **A delayed task**: a callback at a given moment, such as cancelling an order that was not paid within 30 minutes.

All it needs is .NET 10 and a database that you probably have already: MySQL, SQL Server, PostgreSQL or Oracle.

## Features

**Scheduling**

- Cron and one-time tasks, with a cron builder that previews the next run times
- Start, stop, pause, resume, edit or run a task at any time
- Task dependencies: a finished task triggers the next ones and passes on its result
- Delayed tasks with configurable retries, stored in the database so that they survive restarts

**Reliability**

- A lock makes sure that each planned run of a task happens on only one worker; it lives in the database or in Redis
- Workers register themselves and send heartbeats. After a crash, a restart or a network failure they rejoin and load their tasks again
- Runs that could not start in time are recorded as missed, with the reason
- Email alerts to the keepers of a task when a run fails

**Operations**

- A web console for desktop and phone, with a dashboard, statistics, and the log and result of every run
- Automatic cleanup of old logs and run records
- Health endpoint for readiness probes, Docker images and a Docker Compose file
- Runs on Windows and Linux

**Development**

- Plugins need a single NuGet package and one method, and each task loads its code in its own `AssemblyLoadContext`
- New plugin versions are picked up without restarting the worker
- Custom parameters, and configuration files that reload when they change
- A REST API to create and control tasks from your own systems

## Architecture

```mermaid
flowchart LR
    browser([Web console]) --> master
    systems([Your systems]) -- REST API --> master
    subgraph cluster [ScheduleMaster]
        master[Master]
        worker1[Worker 1]
        worker2[Worker 2]
        workern[Worker N]
        master -- HTTP --> worker1 & worker2 & workern
    end
    master --> db[(Database)]
    worker1 & worker2 & workern --> db
    worker1 & worker2 & workern -. optional locks .-> redis[(Redis)]
    worker1 & worker2 & workern -- run --> tasks([HTTP services and plugins])
```

| Part | Role |
| --- | --- |
| **Master** | Web console and REST API. Manages tasks, nodes and users, and stores the plugin packages |
| **Worker** | Schedules and runs the tasks that are assigned to it. Add as many as you need |
| **Database** | Tasks, nodes, logs and run records. The master and all workers use the same one |
| **Redis** | Optional. Holds the task locks instead of the database |

Built with ASP.NET Core 10, Entity Framework Core 10, Quartz.NET, Vue 3 and TypeScript.

## Quick start

With [Docker Compose](https://docs.docker.com/compose/) you get MySQL, a master and a worker with one command. The images are built from the source, so the first start takes a few minutes.

```shell
git clone https://github.com/hey-hoho/ScheduleMasterCore.git
cd ScheduleMasterCore
docker compose up -d --build
```

1. Open <http://localhost:30000> and sign in as `admin` with the password `111111`. You have to choose a new password first. The console is in Chinese.
2. Open **节点管理** (Nodes): the master and `worker1` should be online.
3. Open **任务列表** (Tasks) and create your first task, for example an HTTP task that calls one of your services.

Set `MYSQL_ROOT_PASSWORD` or `MASTER_PORT` in a `.env` file to change the database password or the port of the console. `docker compose down` stops everything; with `-v` it also **deletes the database and the packages**.

To add a worker, copy the `worker` service in `docker-compose.yml` and give it its own name in `NodeSetting__IdentityName` and `NodeSetting__IP`.

## Usage

### Write a plugin task

Add the package to a .NET 10 class library:

```shell
dotnet add package ScheduleMaster
```

Inherit from `TaskBase` and implement `Run`:

```csharp
using Hos.ScheduleMaster.Base;

namespace MyCompany.Jobs;

public class DailyReport : TaskBase
{
    public override void Run(TaskContext context)
    {
        var region = context.GetArgument<string>("region");
        context.WriteLog($"Creating the report for {region}");

        // Available to the next task as context.PreviousResult
        context.Result = new { region, rows = 42 };
    }
}
```

Build it and zip the output **without** `Hos.ScheduleMaster.Base.dll`. The zip must have the name of the assembly, here `MyCompany.Jobs.zip`. Then upload it when you create the task in the console. [`Hos.ScheduleMaster.Demo`](backend/Hos.ScheduleMaster.Demo) has more examples: parameters, configuration files, dependencies, cancellation and dependency injection.

### Create a task through the API

Every request carries a user name and a secret, which is `md5(user + md5(password) + user)` in lower case. This creates a delayed task that calls your service after 30 minutes:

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

A callback can arrive more than once, for example after a retry, so your endpoint has to be idempotent. The [API guide](docs/2-使用API接入任务.md) (Chinese) describes all fields and how to create the other kinds of tasks.

## Deployment

### Requirements

| | Version |
| --- | --- |
| To run | ASP.NET Core Runtime 10 |
| To build | .NET SDK 10, and Node.js 22 or later for the web console |
| Database (one of them) | MySQL 8.0+, SQL Server, PostgreSQL, Oracle 19c+ |
| Optional | Redis, Docker |

### Publish and run

1. Publish both programs. `publish.ps1` (Windows, to `d:/sm-publish`) and `publish.sh` (Linux, to `/home/sm-publish`) do the same.

   ```shell
   dotnet publish backend/Hos.ScheduleMaster.Web -c Release -o publish/master
   dotnet publish backend/Hos.ScheduleMaster.QuartzHost -c Release -o publish/worker1
   ```

2. Edit `appsettings.json` in both folders. Set `DbConnector` to the same database, and `NodeSetting:IP` and `NodeSetting:Port` to the address at which the other nodes reach this one.

3. Start the master. **The first start creates the tables and the `admin` user.**

   ```shell
   cd publish/master
   dotnet Hos.ScheduleMaster.Web.dll
   ```

4. Start the worker. It registers itself and appears in the console.

   ```shell
   cd publish/worker1
   dotnet Hos.ScheduleMaster.QuartzHost.dll --urls http://*:30001
   ```

For another worker, copy the folder, because each worker extracts packages into its own `wwwroot/plugins`, and start it under a different name:

```shell
dotnet Hos.ScheduleMaster.QuartzHost.dll --urls http://*:30002 --identity=worker2 --port=30002
```

<details>
<summary><b>Run the published programs in Docker</b></summary>

Inside a container, `localhost` is the container itself. Use the IP of the host in the connection string; with Docker Desktop, `host.docker.internal` works too.

```shell
# In the publish folder of the master
docker build -t ms_master .
docker run -d -p 30000:30000 --name mymaster ms_master --ip=<host IP>

# In the publish folder of the worker; the program listens on port 8080 in the container
docker build -t ms_worker .
docker run -d -p 30001:8080 --name myworker1 ms_worker --identity=docker-worker1 --ip=<host IP> --port=30001
docker run -d -p 30002:8080 --name myworker2 ms_worker --identity=docker-worker2 --ip=<host IP> --port=30002
```

A worker that is stopped waits for its running tasks, but Docker kills it after 10 seconds. Allow more time with `docker stop -t <seconds>`.

</details>

### Before you go to production

- Put a reverse proxy with HTTPS in front of the master. API secrets and passwords would otherwise travel in plain text.
- Let only the master reach the workers, and only the nodes reach the database and Redis.
- Create a separate user for each system that calls the API. All users have the same rights in the console.
- Keep the clocks of all servers in sync.
- Use `/health/ready` of the worker as its readiness probe, and give workers fixed names, for example with a Kubernetes StatefulSet.

## Configuration

Settings are read from `appsettings.json`. Environment variables override them, with two underscores between the levels, such as `DbConnector__ConnectionString`.

| Setting | Default | Description |
| --- | --- | --- |
| `DbConnector:Provider` | `mysql` | `mysql`, `sqlserver`, `postgresql` or `oracle` |
| `DbConnector:ConnectionString` | | Connection string. The comments in the file have an example for each database |
| `DbConnector:Version` | | Only for Oracle: the major version, `19`, `21` or `23` |
| `AppSettings:AdminDefaultPwd` | `111111` | Master: the password that a user gets when it is reset |
| `NodeSetting:MaxConcurrency` | `20` | Worker: how many tasks run at the same time |
| `NodeSetting:MaxLateSeconds` | `60` | Worker: how long a planned run may wait for a free thread before it is recorded as missed |
| `NodeSetting:MaxDelayedCallbacks` | `100` | Worker: how many delayed callbacks run at the same time |
| `NodeLease:LeaseSeconds` | `30` | Worker: how long after its last heartbeat it counts as offline |
| `LockSetting:Provider` | `default` | Worker: `default` keeps the task locks in the database, `redis` in Redis. All workers must use the same |
| `LockSetting:Redis:ConnectionString` | `localhost:6379` | Worker: Redis address, such as `redis:6379,password=xxx` |
| `LockSetting:Redis:ExpirySeconds` | `30` | Worker: how long the lock of a crashed worker stays. Running tasks renew theirs |

If the workers use Redis and cannot reach it, they do not run the tasks and write a warning to the task log.

<details>
<summary><b>Command line arguments</b></summary>

These override `NodeSetting`, so that one build or image can start several nodes:

| Argument | Description |
| --- | --- |
| `--identity=<name>` | Name of the node, different for every node |
| `--ip=<address>` | Address at which the other nodes reach this one |
| `--port=<port>` | Port at which the other nodes reach this one; for a container, the port on the host |
| `--protocol=http` | Protocol |
| `--priority=<number>` | Initial weight of a worker. Change it in the console once the worker is registered |
| `--maxc=<number>` | `MaxConcurrency` of a worker |
| `--autor=false` | A new worker stays idle until it is enabled in the console. `SMCORE_AUTOR=false` in the environment does the same |

The .NET argument `--urls` sets the address on which a worker listens.

</details>

Mail server, log retention, retries and timeouts are set in the console under **系统设置** (Settings).

## Performance

Measured with MySQL and all programs on one machine (Core Ultra 9 185H, 32 GB):

| Load | Workers | Lost runs | p99 delay |
| --- | --: | --: | --: |
| 400 scheduled HTTP runs per second | 1 | 0 | 1.0 s |
| 500 scheduled HTTP runs per second | 2 | 0 | 0.9 s |
| 200 delayed callbacks per second | 1 | 0 | 1.0 s |
| 300 delayed callbacks per second | 2 | 0 | 1.5 s |
| 100 scheduled + 50 delayed per second, for 10 minutes | 2 | 0 | 0.3 s / 1.0 s |

Your results depend on the hardware, the database and how long the tasks take. See the [report](docs/4-压力测试报告.md) (Chinese) for the details and use the [load test tool](loadtest/README.md) to measure your own setup.

## Upgrading

> [!IMPORTANT]
> Version 3.0 changes the database and does not work with older workers. Back up the database, stop the master and **all** workers, run the script for your database in [`db/upgrade/`](db/upgrade), and then start the new version everywhere.

Read the [upgrade notes](CHANGELOG.md) first. Plugins that reference the `ScheduleMaster` package have to move to .NET 10.

## Screenshots

<details>
<summary><b>Show the console</b></summary>

| | |
| --- | --- |
| ![Tasks](docs/images/tasks.png)<br>Tasks | ![Creating a task](docs/images/task-form.png)<br>Creating a task |
| ![Run log of a task](docs/images/task-log.png)<br>Run log of a task | ![Delayed tasks](docs/images/delayed.png)<br>Delayed tasks |
| ![Nodes](docs/images/nodes.png)<br>Nodes | ![Dashboard](docs/images/dashboard.png)<br>Dashboard |

</details>

## Documentation

The guides are in Chinese. There is also a [wiki](https://github.com/hey-hoho/ScheduleMasterCore/wiki), and the author writes about the project in a [blog](https://www.cnblogs.com/hohoa/category/1628282.html).

| Topic | Guides |
| --- | --- |
| Deployment | [Overview](docs/1-部署方式介绍.md) · [Configuration files](docs/1-配置文件启动.md) · [Command line arguments](docs/1-动态参数启动.md) |
| Usage | [Writing plugins](docs/2-编写业务代码.md) · [REST API](docs/2-使用API接入任务.md) · [Delayed tasks](docs/2-延时任务.md) · [Settings](docs/2-参数配置.md) |
| Internals | [Node registration](docs/3-节点注册流程.md) · [Node life cycle](docs/3-节点生命周期设计.md) |
| Performance | [Test plan](docs/4-压力测试方案.md) · [Report](docs/4-压力测试报告.md) |

## Roadmap

- [ ] Automatic retry of failed runs
- [ ] Task groups
- [ ] Schedules that several tasks share
- [ ] Task and resource monitoring
- [ ] Finer-grained user permissions
- [ ] Richer reports and statistics
- [ ] Redis cache

Ideas and votes are welcome in the [issues](https://github.com/hey-hoho/ScheduleMasterCore/issues).

## Development

```text
backend/    .NET solution: master, worker, plugin base, demo plugins and unit tests
frontend/   Web console (Vue 3) and its end-to-end tests
db/         SQL scripts
docs/       Guides
loadtest/   Load test tool
```

Build and test the backend:

```shell
dotnet build backend/ScheduleMasterCore.sln
dotnet test backend/Hos.ScheduleMaster.xUnitTest
```

A master that is started with `dotnet run` or from the IDE has no pages of its own. Run the development server of the console next to it and open <http://localhost:5173>:

```shell
cd frontend
npm ci
npm run dev
```

Set `SM_MASTER` if the master is not at `http://localhost:30000`. `npm test` runs the unit tests, `npm run build` checks the types and builds the pages, and `npm run e2e` runs the [end-to-end tests](frontend/e2e/README.md).

<details>
<summary><b>Build or host the console separately</b></summary>

Publishing the master builds the console and puts it into `wwwroot`.

- To publish on a machine without Node.js, build `frontend/dist` elsewhere, copy it over and add `-p:BuildFrontend=false` to `dotnet publish`.
- To serve the pages from nginx or another web server, serve `frontend/dist` with `index.html` as the fallback, and forward `/console-api`, `/api` and `/static` to the master.

</details>

## Contributing

Contributions of every kind are welcome.

1. For a bug, open an [issue](https://github.com/hey-hoho/ScheduleMasterCore/issues) with the version, the database and the steps to reproduce it. For a larger change, open one before you start, so that we can agree on the approach.
2. Fork the repository and create a branch.
3. Add tests for what you change, and make sure that the tests of the backend and the console pass.
4. Open a pull request against `master` that says what it changes and why.

## Community

- Questions and bugs: [GitHub issues](https://github.com/hey-hoho/ScheduleMasterCore/issues)
- QQ group: 824535095
- Do you use ScheduleMaster? Tell us in [issue 24](https://github.com/hey-hoho/ScheduleMasterCore/issues/24).

## Sponsor

If ScheduleMaster helps you, you can support its development with any amount. Please leave a note with your donation.

<details>
<summary><b>WeChat and Alipay</b></summary>

<img src="https://i.loli.net/2020/11/23/sfiVUxcbzX3CvO1.png" alt="WeChat" height="260"> <img src="https://i.loli.net/2020/11/23/3Lzrm6QURgnJVsA.png" alt="Alipay" height="260">

</details>

## License

ScheduleMaster is released under the [Apache License 2.0](LICENSE).
