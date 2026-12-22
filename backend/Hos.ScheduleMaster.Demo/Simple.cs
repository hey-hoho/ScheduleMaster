using System;
using Hos.ScheduleMaster.Base;

namespace Hos.ScheduleMaster.Demo
{
    /// <summary>
    /// A simple example: log the current run time
    /// </summary>
    public class Simple : TaskBase
    {
        public override void Run(TaskContext context)
        {
            context.WriteLog($"Current time: {DateTime.Now}");
        }
    }
}
