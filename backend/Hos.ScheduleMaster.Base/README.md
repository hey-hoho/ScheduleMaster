# ScheduleMaster

The base library for plugin tasks of [ScheduleMasterCore](https://github.com/hey-hoho/ScheduleMasterCore), a distributed task scheduling platform for .NET. Write a class, upload it in the web console, and the platform runs it on a cron schedule, on several nodes, with logs, alerts and failover.

[中文说明](https://github.com/hey-hoho/ScheduleMasterCore/blob/master/README_CN.md)

## Usage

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

Build it and zip the output **without** `Hos.ScheduleMaster.Base.dll`. The zip must have the name of the assembly, here `MyCompany.Jobs.zip`. Then upload it when you create the task in the console.

- `context.GetArgument<T>(name)` reads a parameter that was set on the task in the console.
- `context.WriteLog` and `context.WriteError` write to the run log of the task.
- `CancellationToken` tells a long task that it should stop.
- Override `Initialize` to prepare something once, such as loading a configuration file with `SetConfigurationFile`, and `Dispose` to clean up.

## Compatibility

Version 3 works with ScheduleMasterCore 3 and needs .NET 10. For ScheduleMasterCore 2, use version 2.2.0.

## Links

- [Examples](https://github.com/hey-hoho/ScheduleMasterCore/tree/master/backend/Hos.ScheduleMaster.Demo)
- [Changelog](https://github.com/hey-hoho/ScheduleMasterCore/blob/master/CHANGELOG.md)
- [Report a problem](https://github.com/hey-hoho/ScheduleMasterCore/issues)
