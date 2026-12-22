using Hos.ScheduleMaster.Base;
using Hos.ScheduleMaster.QuartzHost.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Hos.ScheduleMaster.QuartzHost.RunnableJob
{
    /// <summary>
    /// Entry point for assembly tasks
    /// by hoho
    /// </summary>
    public class AssemblyJob : RootJob
    {
        /// <summary>
        /// Running the task
        /// </summary>
        /// <param name="context"></param>
        public override void OnExecuting(TaskContext context)
        {
            context.InstanceRun();
        }

        /// <summary>
        /// Run finished
        /// </summary>
        /// <param name="context"></param>
        public override void OnExecuted(TaskContext context)
        {

        }
    }
}
