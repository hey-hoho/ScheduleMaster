
![schedulemaster](https://i.loli.net/2020/11/23/o34pijrvENnexkl.png)

[English](README.md) | 简体中文

各版本的改动见[更新日志](CHANGELOG_CN.md)。

ScheduleMaster是一个开源的分布式任务调度系统，它基于.NET 10平台构建，支持跨平台多节点部署运行。


[![Build Status](https://dev.azure.com/591310381/ScheduleMasterCore/_apis/build/status/ScheduleMasterCore?branchName=master)](https://dev.azure.com/591310381/ScheduleMasterCore/_build/latest?definitionId=4&branchName=master)
![Nuget](https://img.shields.io/nuget/dt/ScheduleMaster)
![GitHub last commit](https://img.shields.io/github/last-commit/hey-hoho/ScheduleMasterCore)
![.NET Core](https://github.com/hey-hoho/ScheduleMasterCore/workflows/.NET%20Core/badge.svg)


## 主要特性
- [x] 简易的Web UI操作；
- [x] 任务动态管理:创建、启动、停止、暂停、恢复、删除等；
- [x] 高可用支持，跨平台多节点部署；
- [x] 数据安全性，不会出现多实例并发调度；
- [x] 节点故障自动恢复：worker崩溃、断网或重启后自动重新加入并加载任务，遗留的任务锁自动回收；
- [x] 支持自定义参数设置；
- [x] 任务插件基于.NET 10开发，引用NuGet包`ScheduleMaster`即可；
- [x] 支持自定义配置文件和热更新；
- [x] 支持设置监护人，运行异常时邮件告警；
- [x] 支持设置任务依赖，自动触发，共享任务结果；
- [x] 插件式开发，任务运行环境隔离，更新程序包后无需重启worker；
- [x] Cron表达式可视化生成，并预览最近的运行时间；
- [x] 全链路日志系统，运行轨迹轻松掌控；
- [x] 系统日志和运行记录可按保留天数自动清理；
- [x] 用户访问控制；
- [x] 提供开放REST API，业务系统可以无缝集成；
- [x] 调度报表统计；
- [ ] 任务分组管理；
- [ ] 计划表拆分实现复用；
- [x] 指定节点运行；
- [x] 支持http任务配置；
- [x] 支持延时任务；
- [ ] 任务监控；
- [ ] 资源监控；
- [x] 可配置HTTP任务的请求超时时间、延时任务回调失败的重试次数和间隔；
- [ ] 任务失败自动重试；
- [ ] 接入redis缓存；
- [x] 多数据库支持：MySQL、SQL Server、PostgreSQL、Oracle；
- [ ] 用户权限更加精细化；
- [ ] 报表统计完善；

<br />

## 技术栈
ASP.NET Core 10、EntityFramework Core 10、MySQL/SQL Server/PostgreSQL/Oracle、Quartz.Net、Vue 3、TypeScript、Vite

<br />

## 系统架构图
![architecture.png](https://i.loli.net/2020/11/23/z2Tglw4EBxNhp3I.png)


## 如何使用

> 使用前请准备好所需环境：`Visual Studio 2026`（或其他支持.NET 10的IDE）、`.NET 10 SDK`、`Node.js 22+`（发布master时会构建前端页面），以及一种数据库：`MySQL 8.0+`、`SQL Server`、`PostgreSQL`或`Oracle 19c+`；`Linux(可选)`、`Docker(可选)`。

下面以MySQL作为数据库，用**配置文件方式**启动为例做介绍，其他方式参考详细文档。

源码分为三部分：`backend/`是.NET解决方案（master、worker、插件基础库和测试），`frontend/`是Web控制台，`db/`是SQL脚本。

下载源码到本地，然后用Visual Studio打开`backend/ScheduleMasterCore.sln`并编译通过。

打开项目Hos.ScheduleMaster.Web根目录下的`appsettings.json`文件，先在`DbConnector`节点中配置数据库：`Provider`为数据库类型（`mysql`、`sqlserver`、`postgresql`、`oracle`），`ConnectionString`为连接字符串（文件中的注释有各数据库的示例），使用Oracle时还要把`Version`设置为数据库的主版本号（如`19`、`21`、`23`）。再找到`NodeSetting`节点，修改`IP`字段为master将要部署的ip地址（master端口为30000不用修改），在项目上右击选择发布...，发布到本地文件夹。

打开项目Hos.ScheduleMaster.QuartzHost根目录下的`appsettings.json`文件，同样先配置`DbConnector`，再找到`NodeSetting`节点，设置worker的名称`IdentityName`，修改`IP`字段为将要部署的ip地址，`Port`字段为要监听的端口（推荐为30001），在项目上右击选择发布...，发布到本地文件夹。如果要新增worker，按同样方式配置`IdentityName、IP、Port`即可，也可以用下面的启动参数覆盖。worker启动后会自动注册到数据库中，在master中可以看到。worker崩溃或连不上数据库时，约30秒（`NodeLease:LeaseSeconds`）后master会显示它下线，问题解决后自动恢复。

任务在多个worker上运行时，worker之间通过抢锁保证每次只有一个worker运行。worker的`appsettings.json`中的`LockSetting`节点设置锁的实现方式：`Provider`为`default`（数据库中的锁记录）或`redis`。使用Redis时要设置`Redis:ConnectionString`（如`localhost:6379`、`redis:6379,password=xxx`）；`Redis:ExpirySeconds`（默认30）是锁在不续期时的有效时间，任务运行期间会自动续期，worker崩溃后它持有的锁在这个时间后自动失效。同一个master下的所有worker必须使用相同的实现方式。连不上Redis时所有worker都不运行该任务，并在任务日志中记录警告。

> 快速发布小贴士：windows平台下用powershell执行脚本`publish.ps1`快速发布到`d:/sm-publish`目录，linux平台下执行脚本`sh publish.sh`快速发布到`/home/sm-publish`目录。

其他发布方式亦可。下面以运行2个worker节点为例：

### 在Windows中运行
* 找到master的发布目录，执行命令`dotnet Hos.ScheduleMaster.Web.dll`启动程序，**首次启动会自动创建数据库表结构并初始化种子数据**，打开浏览器输入ip和端口访问即可（初始用户名`admin`，密码`111111`，首次登录后必须先修改密码）。
* 找到worker的发布目录，执行命令`dotnet Hos.ScheduleMaster.QuartzHost.dll --urls http://*:30001`启动程序，打开浏览器输入ip和端口会看到它的主页，上面有worker的连接状态和正在运行的任务数。
* 把worker的发布目录复制一份（每个worker要有自己的目录，程序包会解压到目录下的`wwwroot/plugins`中），在新目录中执行命令`dotnet Hos.ScheduleMaster.QuartzHost.dll --urls http://*:30002 --identity=worker2 --port=30002`启动第二个worker。
* 登录到master中，可以看到**节点管理**菜单下各节点的运行状态。

### 在Linux中运行
> 运行前请确保机器已经安装好`.NET 10`（ASP.NET Core）运行时环境。

把发布文件复制到Linux中，操作步骤同Windows。

### 用Docker Compose快速体验
仓库根目录的`docker-compose.yml`会从源码构建镜像，并启动MySQL、一个master和一个worker。worker会自动注册到master，不需要其他配置：

```shell
docker compose up -d --build
```

启动后打开 http://localhost:30000 ，用`admin`和密码`111111`登录并按提示修改密码，节点列表中能看到master和`worker1`，可以用自带的`Hos.ScheduleMaster.Demo`程序包创建任务试运行。在`.env`文件中设置`MYSQL_ROOT_PASSWORD`或`MASTER_PORT`可以修改数据库密码或控制台端口。`docker compose down`停止所有容器，加上`-v`会同时删除数据库和程序包。

要再加一个worker，复制`worker`服务，改用不同的`NodeSetting__IdentityName`和`NodeSetting__IP`（即新服务的名称）。

### 在Docker中运行
> 容器中的程序访问不到宿主机的`localhost`，连接字符串中的数据库地址请使用宿主机IP（Docker Desktop中也可以用`host.docker.internal`）。可以在发布前修改`appsettings.json`，也可以运行时用环境变量覆盖，例如`-e "DbConnector__ConnectionString=..."`。

* 在master的发布目录中执行`docker build -t ms_master .`命令生成master镜像，再执行`docker run -d -p 30000:30000 --name="mymaster" ms_master`运行容器。
* 在worker的发布目录中执行`docker build -t ms_worker .`命令生成worker镜像，再执行`docker run -d -p 30001:8080 --name="myworker1" ms_worker --identity=docker-worker1 --ip=你的宿主机IP --port=30001`运行容器启动worker1（.NET 10容器中程序默认监听8080端口）。
* 继续执行`docker run -d -p 30002:8080 --name="myworker2" ms_worker --identity=docker-worker2 --ip=你的宿主机IP --port=30002`运行容器启动worker2。
* 执行`docker ps`查看各容器运行状态，如果运行不起来请检查容器log。

### 开发Web控制台
控制台是`frontend/`目录下的Vue 3应用，通过`/console-api`访问master。发布master时会自动在该目录执行`npm ci`和`npm run build`，并把结果放进master的`wwwroot`，所以部署后仍然只有一个进程。从Visual Studio或用`dotnet run`启动的master不带页面，开发时请配合前端开发服务器使用：

```shell
cd frontend
npm ci
npm run dev
```

然后打开 http://localhost:5173 。如果master不在`http://localhost:30000`，用环境变量`SM_MASTER`指定它的地址。

* `npm test`运行单元测试，`npm run build`检查类型并把页面构建到`frontend/dist`。
* `npm run e2e`对一个运行中的master和两个worker做端到端测试，见[frontend/e2e/README.md](frontend/e2e/README.md)。
* 要在没有Node.js的机器上发布master，先在别处构建好`frontend/dist`并复制过来，再给`dotnet publish`加上`-p:BuildFrontend=false`。
* 要用nginx等其他Web服务器提供页面，把`frontend/dist`作为站点目录、`index.html`作为找不到文件时的默认页，并把`/console-api`、`/api`和`/static`转发到master。

### 启动参数
master和worker都可以用命令行参数覆盖`appsettings.json`中的`NodeSetting`：

| 参数 | 说明 |
| --- | --- |
| `--identity=名称` | 节点名称（`IdentityName`） |
| `--ip=地址` | 其他节点访问本节点使用的地址（`IP`） |
| `--port=端口` | 其他节点访问本节点使用的端口（`Port`），在容器中是宿主机映射的端口 |
| `--protocol=http` | 访问协议（`Protocol`） |
| `--priority=数字` | worker的权重（`Priority`） |
| `--maxc=数字` | worker的最大并发任务数（`MaxConcurrency`） |
| `--autor=false` | worker首次注册后先保持空闲，等管理员在控制台启用，也可以设置环境变量`SMCORE_AUTOR=false` |

worker的监听地址用.NET的`--urls`参数设置。其他配置项都可以用.NET的环境变量方式覆盖，例如`DbConnector__Provider`、`DbConnector__ConnectionString`。

到时间的任务没有空闲线程时会等待。超过`NodeSetting:MaxLateSeconds`（默认60秒）还没能开始，这次运行就会跳过，在运行记录中显示为“错过”，并写明原因。

每个 worker 最多同时进行 100 个延时任务的回调。回调较慢时，可以用`NodeSetting:MaxDelayedCallbacks`调大。

<br />

## 效果图
![仪表盘](docs/images/dashboard.png)

![任务列表](docs/images/tasks.png)

![创建任务](docs/images/task-form.png)

![任务的运行日志](docs/images/task-log.png)

![延时任务](docs/images/delayed.png)

![节点管理](docs/images/nodes.png)

<br />

## 文档

- https://github.com/hey-hoho/ScheduleMasterCore/wiki

<br />

## 交流学习

QQ群：824535095

<br />

## 使用情况

- https://github.com/hey-hoho/ScheduleMasterCore/issues/24

<br />

## 赞赏

金额请随意，赞赏请备注~

![wechat.png](https://i.loli.net/2020/11/23/sfiVUxcbzX3CvO1.png)
![alipay.png](https://i.loli.net/2020/11/23/3Lzrm6QURgnJVsA.png)
