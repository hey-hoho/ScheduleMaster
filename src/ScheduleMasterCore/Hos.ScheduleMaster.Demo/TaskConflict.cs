using Hos.ScheduleMaster.Base;
using System;
using System.Collections.Generic;
using System.Text;

namespace Hos.ScheduleMaster.Demo
{
    public class TaskConflict : TaskBase
    {
        public override void Run(TaskContext context)
        {
            //Sleep 10 seconds to simulate slow business work; the task is set to run every 5 seconds
            System.Threading.Thread.Sleep(new Random().Next(6000, 10000));
            context.WriteLog("TaskConflictDemo: I'm done~");
        }
    }
}
