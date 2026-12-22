
![schedulemaster](https://i.loli.net/2020/11/23/o34pijrvENnexkl.png)

English | [简体中文](README_CN.md)

ScheduleMaster is an open-source distributed job scheduling system. It is built on .NET 10 and runs cross-platform on multiple nodes.


[![Build Status](https://dev.azure.com/591310381/ScheduleMasterCore/_apis/build/status/ScheduleMasterCore?branchName=master)](https://dev.azure.com/591310381/ScheduleMasterCore/_build/latest?definitionId=4&branchName=master)
![Nuget](https://img.shields.io/nuget/dt/ScheduleMaster)
![PowerShell Gallery](https://img.shields.io/powershellgallery/p/DNS.1.1.1.1)
![GitHub last commit](https://img.shields.io/github/last-commit/hey-hoho/ScheduleMasterCore)
![.NET Core](https://github.com/hey-hoho/ScheduleMasterCore/workflows/.NET%20Core/badge.svg)


## Features
- [x] Simple web UI;
- [x] Dynamic task management: create, start, stop, pause, resume, delete and more;
- [x] High availability, cross-platform multi-node deployment;
- [x] Data safety: a task is never scheduled by several instances at once;
- [x] Custom parameters;
- [x] Supports .NET Core and .NET Framework (4.6.1+);
- [x] Custom configuration files with hot reload;
- [x] Task keepers get email alerts when a run fails;
- [x] Task dependencies: automatic triggering and shared task results;
- [x] Plugin-based development with isolated task environments;
- [x] End-to-end logging, so every run can be traced;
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
- [x] Configurable failure policies (retries, timeouts, etc.);
- [ ] Redis cache;
- [x] Multiple database types;
- [ ] Finer-grained user permissions;
- [ ] Richer reports and statistics;

<br />

## Tech stack
ASP.NET Core 10, Entity Framework Core 10, MySQL/SQL Server/PostgreSQL/Oracle, Quartz.NET, BeyondAdmin, jQuery...

<br />

## Architecture
![architecture.png](https://i.loli.net/2020/11/23/z2Tglw4EBxNhp3I.png)


## Getting started

> Prerequisites: `Visual Studio 2026` (or another IDE that supports .NET 10), `.NET 10 SDK`, `MySQL 8.0 (optional)`, `SQL Server (optional)`, `PostgreSQL (optional)`, `CentOS (optional)`, `Docker (optional)`.

The steps below use MySQL as the database and start the system **with configuration files**. See the documentation for the other ways.

Download the source code, open the solution in Visual Studio and build it.

Open `appsettings.json` in the root of the Hos.ScheduleMaster.Web project. First set the MySQL connection string so the database can be reached. Then, in the `NodeSetting` section, set `IP` to the IP address the master will be deployed on (the master port is 30000 and does not need to change). Right-click the project, choose Publish... and publish it to a local folder.

Open `appsettings.json` in the root of the Hos.ScheduleMaster.QuartzHost project. Set the MySQL connection string here too, then, in the `NodeSetting` section, set the worker name `IdentityName`, set `IP` to the IP address it will be deployed on and `Port` to the port it listens on (30001 recommended). Right-click the project, choose Publish... and publish it to a local folder. To add more workers, configure `IdentityName`, `IP` and `Port` the same way. A worker writes its own information to the database when it starts, and it then shows up in the master.

> Quick publish tip: on Windows, run `publish.ps1` in PowerShell to publish to `d:/sm-publish`; on Linux, run `sh publish.sh` to publish to `/home/sm-publish`.

Any other way of publishing works too. The example below runs 2 worker nodes:

### Run on Windows
* In the master's publish folder, run `dotnet Hos.ScheduleMaster.Web.dll`. **On first start it creates the database schema and seed data automatically.** Open the IP and port in a browser (initial user name `admin`, password `111111`).
* In the worker's publish folder, run `dotnet Hos.ScheduleMaster.QuartzHost.dll --urls http://*:30001`. Opening the IP and port in a browser shows a welcome page, which means the worker has started.
* Change the worker's `appsettings.json` to the worker2 settings (skip this if you already did before publishing) and run `dotnet Hos.ScheduleMaster.QuartzHost.dll --urls http://*:30002`.
* Log in to the master; the **节点管理** (Nodes) menu shows the status of each node. The web UI is in Chinese.

### Run on Linux (CentOS)
> Make sure the `.NET 10` (ASP.NET Core) runtime is installed first.

Copy the published files to CentOS; the steps are the same as on Windows.

### Run in Docker
* In the master's publish folder, run `docker build -t ms_master .` to build the master image, then `docker run -d -p 30000:30000 --name="mymaster" ms_master` to start the container.
* In the worker's publish folder, run `docker build -t ms_worker .` to build the worker image, then `docker run -d -p 30001:80 --name="myworker1" ms_worker bash --identity=docker-worker1 --ip=<your host IP> --port=30001` to start worker1.
* Then run `docker run -d -p 30002:80 --name="myworker2" ms_worker bash --identity=docker-worker2 --ip=<your host IP> --port=30002` to start worker2.
* Run `docker ps` to check the containers. If one does not start, check its log.

<br />

## Screenshots
![image.png](https://i.loli.net/2020/11/23/GHgZONf3MADIX1x.png)

![image.png](https://i.loli.net/2020/11/23/rx9ncZX6Bhv75tH.png)

![image.png](https://i.loli.net/2020/11/23/sFOyZQX8C31Pu7V.png)

![image.png](https://i.loli.net/2020/11/23/A3HZ7kTQymL6tud.png)

![image.png](https://i.loli.net/2020/11/23/vjYHG3KLtFiWEmO.png)

![image.png](https://i.loli.net/2020/11/23/MAEt1Hdeyz3NOXl.png)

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
