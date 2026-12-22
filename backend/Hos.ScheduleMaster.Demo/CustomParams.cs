using Hos.ScheduleMaster.Base;
using System;
using System.Collections.Generic;
using System.Text;

namespace Hos.ScheduleMaster.Demo
{
    /// <summary>
    /// Shows how to read custom parameters
    /// </summary>
    public class CustomParams : TaskBase
    {
        public override void Run(TaskContext context)
        {
            context.WriteLog($"Got parameter first: {context.GetArgument<int>("first")}");
            context.WriteLog($"Got parameter second: {context.GetArgument<int>("second")}");
            context.WriteLog($"Got parameter xxoo: {context.GetArgument<string>("xxoo")}");
        }
    }
}
