# Changelog

English | [简体中文](CHANGELOG_CN.md)

All notable changes to ScheduleMaster are listed here. The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [3.0.0] - 2026-12-30

This release moves the platform to .NET 10, fixes the long-standing package reload and lock problems, and adds a cron builder and automatic log cleanup. It also includes the changes merged into master after 2.2: the move to .NET 6, Oracle support (#84) and dependency updates.

### Upgrade notes

- The master and workers need the .NET 10 runtime, and the Docker images are based on `mcr.microsoft.com/dotnet/aspnet:10.0`.
- `Hos.ScheduleMaster.Base` targets `net10.0`, so plugin projects that reference it must target .NET 10.
- MySQL now uses the official `MySql.EntityFrameworkCore` provider instead of Pomelo. `SslMode=None` in existing connection strings is still accepted and treated as `SslMode=Disabled`.
- Oracle needs 19c or later; set `DbConnector:Version` to the major version (`19`, `21` or `23`).
- Inside a .NET 10 container the worker listens on port 8080, so map the host port to 8080 instead of 80.
- The worker API rejects requests without the access secret that the worker wrote to its row in `servernodes`.
- Workers of older versions do not work with this one, so upgrade all nodes together.
- Workers always register themselves. `SMCORE_AUTOR=false` now means that a new worker stays idle until it is enabled in the console, and it needs its own `NodeSetting` like any other worker. `SMCORE_WORKEROF` is no longer used.
- Two workers with the same `IdentityName` no longer run at the same time: the second one waits until the first has stopped.
- A worker that was set to rest stays idle after a restart. The weight in `NodeSetting:Priority` is only the initial value; change it in the console afterwards.
- The setting `System_WorkerUnHealthTimes` is no longer used; `NodeLease:LeaseSeconds` of the worker (30 by default) decides when it counts as offline.
- New settings are added to existing databases when the master starts. An upgraded database keeps all its system logs; set `System_LogRetentionDays` to have old ones deleted automatically, as new installations do after 90 days.
- An HTTP task now fails when the status code of the response is not 2xx: its keepers get the alert mail and its next tasks are not triggered. Check that the addresses of your tasks do not answer with another code on success.
- `servernodes`, `schedules`, `schedulelocks`, `scheduledelayeds` and `scheduletraces` have new columns, `systemusers` has a new column and a longer one, and there are new indexes. Stop the master and all workers and run the script for your database in `db/upgrade/` before starting 3.0.0; without it the master and workers refuse to start and name the script to run.
- A planned run that finds no free thread now waits up to 60 seconds instead of 5. A task that takes longer than its interval therefore also falls up to 60 seconds behind instead of 5. Change it with `NodeSetting:MaxLateSeconds` on the worker.
- Publishing the master needs Node.js 22 or later, because it builds the web console; `-p:BuildFrontend=false` publishes a console that was built elsewhere. Running the published master does not need Node.js.
- The repository is now `hey-hoho/ScheduleMaster`, without `Core`. The old address still leads to it.
- The .NET solution moved from `src/ScheduleMasterCore.sln` to `backend/ScheduleMaster.sln`, and the SQL scripts from `src/db/` to `db/`. `db.sql` and `add_index.sql`, for creating the tables by hand, are now one file for MySQL, `db/ddl.sql`.

### Added

- A new web console, written in Vue 3 in `frontend/`, that replaces all the old pages and also works on phones. The dashboard lists what needs attention and what runs today; the run log of a task shows each run with its result, duration and error; lists keep their filters in the address, and the addresses of the old pages lead to the new ones.
- Whoever signs in to the console with an initial password (`111111`, or the one in `AppSettings:AdminDefaultPwd` that a reset sets) has to change it before doing anything else. This also applies to existing accounts that still use it. The open API still accepts such an account; its secret changes with the password.
- A page to change your own password. The password also signs calls to the open API, so programs that use the account need the new one.
- A home page for the worker that shows whether it is connected, how many tasks it is running and holds, and how long it has been up. It needs no login, so it shows no addresses or task names.
- End-to-end tests of the console, which run against a real master and two workers.
- A cron expression builder on the task create and edit pages, with presets, parsing of an existing expression and a preview of the next run times; invalid expressions are rejected when the task is saved (#76).
- Automatic cleanup of old system logs and run traces, set with `System_LogRetentionDays` (90 by default) and `System_TraceRetentionDays` (0 by default); 0 keeps everything (#66).
- Workers hold their name with a lease in the database and renew it with heartbeats. A worker that crashed, restarted or lost the network comes back without anyone connecting it (#69), and one that is cut off from the database stops firing tasks before another process can take over its name.
- Workers compare their tasks with the database every 10 seconds. Stopping, pausing, resuming, editing and starting a task no longer fail because a worker does not answer; it catches up by itself, and the console names the nodes that load a started task later.
- The list of nodes shows how long each node has been up and how many tasks it has, and the host ID instead of the host name: the machine ID of the operating system, or the container ID in a container.
- `/health/ready` on the worker, which answers 200 only while it is registered, for readiness probes.
- Oracle support, and the `DbConnector:Version` setting (#84).
- Each run record shows what started it: the plan of the task, a user, or the task before it. The page of a task lists the tasks that trigger it. Runs from before the upgrade have no record of it.
- A "send test email" button on the email settings page. It sends with the settings as they are in the form, before they are saved, and explains a failure: the server cannot be reached, the account or password is wrong, or the server refused the mail.
- Redis as an alternative to the database for the lock that keeps a task from running on two workers at once, chosen with `LockSetting:Provider` (`default` or `redis`) in the worker's `appsettings.json`. A Redis lock is renewed while the task runs and expires on its own if the worker crashes.
- A `docker-compose.yml` that builds the images from source and starts MySQL, a master and a worker that registers itself, with one command.
- An English README; the Chinese one is now README_CN.md. This changelog also has a Chinese version, CHANGELOG_CN.md.
- Unit tests for the services, the worker's lock, run tracer, delayed tasks and API validation, and the common helpers. They run on an in-memory SQLite database and need no database server; the Redis lock tests use the Redis in `SM_TEST_REDIS` (default `localhost:6379`) and are skipped when it is not running.

### Changed

- Delayed tasks are run from the database instead of from a queue in the memory of the workers. Every second each worker claims the ones that are due, so any of the workers of a task can make the next attempt, and when one crashes during a callback another repeats it after three minutes. The receiver should therefore be able to handle the same callback twice. A callback without an answer fails after 100 seconds.
- Indexes for the logs and runs of one task and for the delayed tasks that are due, so that these are found quickly in big tables.
- The master serves the console as static files and answers it with JSON under `/console-api`; the Razor pages, jQuery and the theme skins are gone. The open API under `/api` is unchanged.
- Upgraded to .NET 10, EF Core 10, Quartz 3.22, Npgsql 10 and Oracle.EntityFrameworkCore 10.23 (earlier upgraded from .NET Core 3.1 to .NET 6 in #84).
- Updated MailKit to 4.16.0 and Newtonsoft.Json to 13.0.4.
- The worker downloads a task package only when it changed, extracts it to a staging folder and swaps it in, so files removed from the package do not linger.
- Lock, run trace and log cleanup SQL is generated by EF Core for each database instead of being written by hand.
- When a task cannot be started or resumed, the message says why and on which node. A task that is running but cannot be loaded, for example after its node restarted, is tried again after 10 seconds and then less and less often, instead of never.
- "Run now" goes on to another node when the first one cannot be reached.
- Overlapping runs of the same task are recorded as conflicts and logged as warnings instead of being reported as successful.
- The number of runs of each day is added up on each worker and written every three seconds, instead of twice for every run. All workers had to wait for the same database row, which limited them together. The numbers on the dashboard may therefore be a few seconds old, and a worker that crashes loses the counts of its last seconds; the run records are not affected.
- The master and workers no longer print several lines on the console for every HTTP call they make; warnings and errors still appear. An `appsettings.json` of your own needs `"System.Net.Http.HttpClient": "Warning"` under `Logging:LogLevel` for that.
- Code comments and developer-facing messages are in English; pages and user-facing messages stay in Chinese.

### Fixed

- Updated task packages were not picked up by the worker until it restarted (#83, #59).
- A worker that crashed while running a task left its lock behind and the task never ran again (#50).
- Task logs and the system log queue were not thread safe, and one database error stopped log writing for good (#57).
- On Oracle the worker never got a task lock, so tasks never ran.
- On PostgreSQL the master failed to start because local times were mapped to `timestamp with time zone`.
- The worker API secret check let empty secrets through and logged the received secret.
- The system log list could only reach the latest 600 entries and showed empty pages for short lists.
- The task list ignored the worker filter when a user filter was also set.
- Picking workers never finished when a worker with priority 0 was needed to fill the count.
- The delayed task detail page showed an empty task instead of "not found" for an unknown id.
- AES decryption cut off long strings.
- The worker's configuration refresh could fail when it ran before the app had started.
- An HTTP task or a delayed task callback was recorded as failed when the response had no `Content-Type`, although it had succeeded.
- On MySQL and Oracle a task that was running when the database connection stopped answering never ran again until the worker was restarted. Every database call now ends, after 40 seconds at the latest unless the connection string allows a longer timeout.
- A task that had run without an error was reported as failed when its result could not be saved.
- A one-time task without a start time ran again whenever the master or a worker restarted.
- Running a task by hand cleared its next run time.
- A delayed task that was cancelled, or already called back by hand, could still call back from a worker that had missed the request.
- A task started right at the turn of a minute could be removed from its worker again while the console showed it as running.
- HTTP tasks were recorded as successful when the server answered with an error such as 404 or 500.
- After a restart of its worker a delayed task waited for its whole delay again, and with absolute times one that came due in the meantime never ran. It now waits for the rest of the time, and an overdue one runs at once.
- A delayed task that was cancelled during its callback could become active again.
- A next task was silently skipped when it was not assigned to the node that ran the task before it. It now runs on one of its own nodes, and a warning is logged when no node can run it.
- When the clocks of the workers differed by more than a second, the same planned run could happen on more than one of them; a short task also held its thread for another second to avoid that. The planned time of each run is now recorded in the database, also with the Redis lock.
- Planned runs that could not start in time, because all threads were busy or the previous run took too long, were skipped without a trace. They now leave a run record with the result "missed" and the reason, and the dashboard points them out. Runs that are planned while a task is paused are neither recorded nor made up for.
- With many tasks or requests at the same time, the master and workers could stand still for seconds, because .NET adds threads only slowly once every processor has one. Workers now allow twice `MaxConcurrency` plus 100 threads to start at once and the master 200; they are only created when needed.
- Workers no longer wait for the next second when more delayed tasks are due than they can run at once, so a node is not limited to 100 callbacks per second. `NodeSetting:MaxDelayedCallbacks` sets how many it makes at the same time (100 by default). Nodes that share tasks no longer all go for the same ones.
- With hundreds of thousands of waiting delayed tasks, workers started due ones seconds late, because they counted all waiting tasks first, only to show the number. The count now runs on its own and less often the longer it takes.
- A one-time task with an end time could run a second time a minute later.
- Delayed tasks could be lost or late when many were added at the same time.
- After a change of the HTTP request timeout, tasks that were already started kept the old one until they were stopped and started again. The setting is now read for every run, and the log of a run that timed out says how many seconds it waited instead of only "A task was canceled".
- The worker never released the package of a one-time task after its run, or of a recurring task after its end time, not even when the task was stopped, so its memory grew with the number of such tasks. An assembly task that could not be started took up more memory with every retry as well.
- The task logs of the last few seconds could be lost when a task was stopped.
- The open API `GET /api/Task/QueryList` answered with 500 unless both `pageNumber` and `pageSize` were given. Both can be left out now, for the first page and 10 tasks per page, and a value that is not a number gets a 400.
- The tasks in the answer of the same API always had the type 0 and no cron expression, end time, assembly, remark, parameters or creator.
- Deleted users still got the alert mails of the tasks they had been watching.
- On Oracle, creating the first user after installation failed, and logs with a message or stack trace over 2000 characters were lost, together with the others written at the same time; such texts are now shortened.

### Security

- Passwords are saved as salted PBKDF2 hashes instead of plain MD5. The master replaces the old hashes when it starts, so users keep their passwords and API clients their secrets, but everyone has to sign in to the console again. The user name an API client sends must now have the same upper and lower case as in the console.
- Task package names are validated on upload and download, and only `.zip` files are accepted.

## [2.2] - 2020-10-18

### Added

- SQL Server and PostgreSQL support, with tables created automatically.
- A maximum concurrency setting for each worker (#38).

### Changed

- `Hos.ScheduleMaster.Base` targets netstandard2.0, so task plugins can also be built on .NET Framework.
- Improved run statistics.

### Fixed

- #28, #31, #32, #33 and #39.
- Getting the current time on SQL Server.
- The database lock failed to release because its context had already been disposed.

## [2.1] - 2020-05-21

### Added

- HTTP tasks.
- Delayed tasks.
- Starting the master and workers from configuration files.
- Editing nodes.

### Changed

- HTTP calls use `IHttpClientFactory`.

## [1.0] - 2020-01-14

First release: a master to manage assembly tasks and a worker to run them, on MySQL.

[3.0.0]: https://github.com/hey-hoho/ScheduleMaster/compare/v2.2...v3.0.0
[2.2]: https://github.com/hey-hoho/ScheduleMaster/compare/v2.1...v2.2
[2.1]: https://github.com/hey-hoho/ScheduleMaster/compare/v1.0...v2.1
[1.0]: https://github.com/hey-hoho/ScheduleMaster/releases/tag/v1.0
