using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hos.ScheduleMaster.Base;
using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Models;
using Hos.ScheduleMaster.QuartzHost.Common;

namespace Hos.ScheduleMaster.QuartzHost.HosSchedule
{
    public class AssemblySchedule : IHosSchedule
    {
        public ScheduleEntity Main { get; set; }
        public Dictionary<string, object> CustomParams { get; set; }
        public List<KeyValuePair<string, string>> Keepers { get; set; }
        public Dictionary<Guid, string> Children { get; set; }
        public TaskBase RunnableInstance { get; set; }

        public CancellationTokenSource CancellationTokenSource { get; set; }

        private PluginLoadContext loadContext;


        public void CreateRunnableInstance(ScheduleContext context)
        {
            loadContext = AssemblyHelper.LoadAssemblyContext(context.Schedule.Id, context.Schedule.AssemblyName);
            RunnableInstance = AssemblyHelper.CreateTaskInstance(
                loadContext,
                context.Schedule.Id,
                context.Schedule.AssemblyName,
                context.Schedule.ClassName
            );
            if (RunnableInstance == null)
            {
                throw new InvalidCastException($"Failed to create the task instance; make sure the target task derives from TaskBase. Assembly: {context.Schedule.AssemblyName}, type: {context.Schedule.ClassName}");
            }
        }

        public Type GetQuartzJobType()
        {
            return typeof(RunnableJob.AssemblyJob);
        }

        public void Dispose()
        {
            RunnableInstance = null;
            var context = loadContext;
            loadContext = null;
            AssemblyHelper.UnLoadAssemblyLoadContext(context);
        }
    }
}
