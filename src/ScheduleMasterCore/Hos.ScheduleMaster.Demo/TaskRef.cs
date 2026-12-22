using Hos.ScheduleMaster.Base;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Hos.ScheduleMaster.Demo
{
    /// <summary>
    /// Shows how to use task dependencies
    /// </summary>
    public class TaskRef : TaskBase
    {
        public override void Run(TaskContext context)
        {
            //The earlier task can do its business work and pass a result on to the next task
            //.................
            //do something
            //.................
            context.Result = new { success = true, message = "Hello to the tasks after me~" };
        }
    }

    public class TaskRefNext : TaskBase
    {
        public override void Run(TaskContext context)
        {
            context.WriteLog(System.Text.RegularExpressions.Regex.Unescape($"Received the previous result: {JsonSerializer.Serialize(context.PreviousResult)}"));
        }
    }
}
