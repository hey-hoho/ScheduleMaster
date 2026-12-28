
![schedulemaster](https://i.loli.net/2020/11/23/o34pijrvENnexkl.png)

English | [简体中文](README_CN.md)

See the [changelog](CHANGELOG.md) for what changed in each version.

ScheduleMaster is an open-source distributed job scheduling system. It is built on .NET 10 and runs cross-platform on multiple nodes.


[![Build Status](https://dev.azure.com/591310381/ScheduleMasterCore/_apis/build/status/ScheduleMasterCore?branchName=master)](https://dev.azure.com/591310381/ScheduleMasterCore/_build/latest?definitionId=4&branchName=master)
![Nuget](https://img.shields.io/nuget/dt/ScheduleMaster)
![GitHub last commit](https://img.shields.io/github/last-commit/hey-hoho/ScheduleMasterCore)
![.NET Core](https://github.com/hey-hoho/ScheduleMasterCore/workflows/.NET%20Core/badge.svg)


## Features
- [x] Simple web UI;
- [x] Dynamic task management: create, start, stop, pause, resume, delete and more;
- [x] High availability, cross-platform multi-node deployment;
- [x] Data safety: a task is never scheduled by several instances at once;
- [x] Automatic recovery from node failures: a worker that crashed, restarted or lost the network joins again and loads its tasks by itself, and leftover task locks are released;
- [x] Custom parameters;
- [x] Task plugins are written on .NET 10 by referencing the `ScheduleMaster` NuGet package;
- [x] Custom configuration files with hot reload;
- [x] Task keepers get email alerts when a run fails;
- [x] Task dependencies: automatic triggering and shared task results;
- [x] Plugin-based development with isolated task environments; updated packages are picked up without restarting the worker;
- [x] Visual cron expression builder with a preview of the next run times;
- [x] End-to-end logging, so every run can be traced;
- [x] System logs and run records can be cleaned automatically after a retention period;
- [x] User access control;
- [x] Open REST API for seamless integration with business systems;
- [x] Scheduling reports and statistics;
- [ ] Task groups;
- [ ] Reusable, separate schedules;
- [x] Run on specified nodes;
- [x] HTTP tasks;
- [x] Delayed tasks;
- [ ] Task monitoring;
- [ ] Resource monitoring;
- [x] Configurable HTTP task request timeout, and retry count and interval for failed delayed-task callbacks;
- [ ] Automatic retry of failed task runs;
- [ ] Redis cache;
- [x] Multiple databases: MySQL, SQL Server, PostgreSQL, Oracle;
- [ ] Finer-grained user permissions;
- [ ] Richer reports and statistics;

<br />

## Tech stack
ASP.NET Core 10, Entity Framework Core 10, MySQL/SQL Server/PostgreSQL/Oracle, Quartz.NET, Vue 3, TypeScript, Vite

<br />

## Architecture
![architecture.png](https://i.loli.net/2020/11/23/z2Tglw4EBxNhp3I.png)


## Getting started

> Prerequisites: `Visual Studio 2026` (or another IDE that supports .NET 10), `.NET 10 SDK`, `Node.js 22+` (publishing the master builds its web pages), and one database: `MySQL 8.0+`, `SQL Server`, `PostgreSQL` or `Oracle 19c+`; `Linux (optional)`, `Docker (optional)`.

The steps below use MySQL as the database and start the system **with configuration files**. See the documentation for the other ways.

The source code has three parts: `backend/` holds the .NET solution (master, worker, plugin base and tests), `frontend/` the web console, and `db/` the SQL scripts.

Download the source code, open `backend/ScheduleMasterCore.sln` in Visual Studio and build it.

Open `appsettings.json` in the root of the Hos.ScheduleMaster.Web project. First configure the database in the `DbConnector` section: `Provider` is the database type (`mysql`, `sqlserver`, `postgresql`, `oracle`) and `ConnectionString` the connection string (the comment in the file has an example for each database); for Oracle, also set `Version` to the database's major version (such as `19`, `21`, `23`). Then, in the `NodeSetting` section, set `IP` to the IP address the master will be deployed on (the master port is 30000 and does not need to change). Right-click the project, choose Publish... and publish it to a local folder.

Open `appsettings.json` in the root of the Hos.ScheduleMaster.QuartzHost project. Configure `DbConnector` here too, then, in the `NodeSetting` section, set the worker name `IdentityName`, set `IP` to the IP address it will be deployed on and `Port` to the port it listens on (30001 recommended). Right-click the project, choose Publish... and publish it to a local folder. To add more workers, configure `IdentityName`, `IP` and `Port` the same way, or override them with the startup arguments below. A worker registers itself in the database when it starts, and it then shows up in the master. If it crashes or loses the database, the master shows it as offline after about 30 seconds (`NodeLease:LeaseSeconds`), and it comes back by itself when the problem is gone.

When a task runs on several workers, they take a lock so that each run happens on only one of them. The `LockSetting` section of the worker's `appsettings.json` chooses where the lock lives: `Provider` is `default` (lock rows in the database) or `redis`. For Redis, set `Redis:ConnectionString` (such as `localhost:6379` or `redis:6379,password=xxx`); `Redis:ExpirySeconds` (30 by default) is how long a lock lasts without renewal: a running task keeps renewing it, and the locks of a worker that crashes expire after that time. Every worker of a master must use the same provider. If Redis cannot be reached, no worker runs the task, and a warning is written to the task's log.

> Quick publish tip: on Windows, run `publish.ps1` in PowerShell to publish to `d:/sm-publish`; on Linux, run `sh publish.sh` to publish to `/home/sm-publish`.

Any other way of publishing works too. The example below runs 2 worker nodes:

### Run on Windows
* In the master's publish folder, run `dotnet Hos.ScheduleMaster.Web.dll`. **On first start it creates the database tables and seed data automatically.** Open the IP and port in a browser (initial user name `admin`, password `111111`; you have to change the password after the first login).
* In the worker's publish folder, run `dotnet Hos.ScheduleMaster.QuartzHost.dll --urls http://*:30001`. Opening the IP and port in a browser shows its home page with the state of the worker and how many tasks it is running.
* Make a copy of the worker's publish folder (each worker needs its own folder, because task packages are extracted to its `wwwroot/plugins`), and in the copy run `dotnet Hos.ScheduleMaster.QuartzHost.dll --urls http://*:30002 --identity=worker2 --port=30002` to start a second worker.
* Log in to the master; the **节点管理** (Nodes) menu shows the status of each node. The web UI is in Chinese.

### Run on Linux
> Make sure the `.NET 10` (ASP.NET Core) runtime is installed first.

Copy the published files to Linux; the steps are the same as on Windows.

### Quick start with Docker Compose
`docker-compose.yml` in the repository root builds the images from source and starts MySQL, a master and a worker. The worker registers itself with the master, so no other setup is needed:

```shell
docker compose up -d --build
```

Then open http://localhost:30000 and sign in as `admin` with the password `111111`, which you have to change first; the node list shows the master and `worker1`, and you can create a task with the bundled `Hos.ScheduleMaster.Demo` package. Set `MYSQL_ROOT_PASSWORD` or `MASTER_PORT` in a `.env` file to change the database password or the console port. `docker compose down` stops everything; add `-v` to delete the database and packages too.

To add another worker, copy the `worker` service with a different `NodeSetting__IdentityName` and `NodeSetting__IP` (its service name).

### Run in Docker
> Inside a container, `localhost` is the container itself, not the host. Use the host's IP for the database in the connection string (with Docker Desktop, `host.docker.internal` also works). Change `appsettings.json` before publishing, or override it at run time with an environment variable such as `-e "DbConnector__ConnectionString=..."`.

* In the master's publish folder, run `docker build -t ms_master .` to build the master image, then `docker run -d -p 30000:30000 --name="mymaster" ms_master` to start the container.
* In the worker's publish folder, run `docker build -t ms_worker .` to build the worker image, then `docker run -d -p 30001:8080 --name="myworker1" ms_worker --identity=docker-worker1 --ip=<your host IP> --port=30001` to start worker1 (in .NET 10 containers the app listens on port 8080 by default).
* Then run `docker run -d -p 30002:8080 --name="myworker2" ms_worker --identity=docker-worker2 --ip=<your host IP> --port=30002` to start worker2.
* Run `docker ps` to check the containers. If one does not start, check its log.

### Developing the web console
The console is a Vue 3 application in `frontend/` that talks to the master through `/console-api`. Publishing the master runs `npm ci` and `npm run build` there and puts the result into the master's `wwwroot`, so one process serves both. A master started from Visual Studio or with `dotnet run` has no pages of its own; use the development server with it:

```shell
cd frontend
npm ci
npm run dev
```

Then open http://localhost:5173. Set the environment variable `SM_MASTER` if the master is not at `http://localhost:30000`.

* `npm test` runs the unit tests, and `npm run build` checks the types and builds the pages into `frontend/dist`.
* `npm run e2e` runs the end-to-end tests against a running master and two workers; see [frontend/e2e/README.md](frontend/e2e/README.md).
* To publish the master on a machine without Node.js, build `frontend/dist` elsewhere, copy it over and add `-p:BuildFrontend=false` to `dotnet publish`.
* To serve the pages from another web server such as nginx, serve `frontend/dist` with `index.html` as the fallback, and forward `/console-api`, `/api` and `/static` to the master.

### Startup arguments
The master and workers accept these arguments, which override `NodeSetting` in `appsettings.json`:

| Argument | Description |
| --- | --- |
| `--identity=<name>` | Node name (`IdentityName`), different for every worker |
| `--ip=<address>` | Address other nodes use to reach this node (`IP`) |
| `--port=<port>` | Port other nodes use to reach this node (`Port`); in a container, the host port it is mapped to |
| `--protocol=http` | Protocol (`Protocol`) |
| `--priority=<number>` | Initial worker weight (`Priority`); once the worker is registered, change it in the console |
| `--maxc=<number>` | Maximum number of concurrent tasks on a worker (`MaxConcurrency`) |
| `--autor=false` | A worker that registers for the first time stays idle until an administrator enables it in the console. The environment variable `SMCORE_AUTOR=false` does the same |

A worker's listening address is set with the .NET `--urls` argument. Any other setting can be overridden with .NET environment variables, for example `DbConnector__Provider` and `DbConnector__ConnectionString`.

A planned run that finds no free thread waits for one. If it could not start within `NodeSetting:MaxLateSeconds` (60 by default), it is skipped and shown as missed in the run records, with the reason.

A worker makes up to 100 callbacks of delayed tasks at the same time. When callbacks are slow, `NodeSetting:MaxDelayedCallbacks` allows more.

<br />

## Screenshots
![Dashboard](docs/images/dashboard.png)

![Tasks](docs/images/tasks.png)

![Creating a task](docs/images/task-form.png)

![Run log of a task](docs/images/task-log.png)

![Delayed tasks](docs/images/delayed.png)

![Nodes](docs/images/nodes.png)

<br />

## Documentation

- https://github.com/hey-hoho/ScheduleMasterCore/wiki

<br />

## Community

QQ group: 824535095

<br />

## Who uses it

- https://github.com/hey-hoho/ScheduleMasterCore/issues/24

<br />

## Sponsor

Any amount is welcome; please leave a note with your donation~

![wechat.png](https://i.loli.net/2020/11/23/sfiVUxcbzX3CvO1.png)
![alipay.png](https://i.loli.net/2020/11/23/3Lzrm6QURgnJVsA.png)
