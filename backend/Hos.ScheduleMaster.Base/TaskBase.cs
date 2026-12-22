using Hos.ScheduleMaster.Base.Dto;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Hos.ScheduleMaster.Base
{
    /// <summary>
    /// Abstract base class for tasks; every task must inherit from it
    /// by hoho
    /// </summary>
    public abstract class TaskBase : MarshalByRefObject, IDisposable
    {
        //Written by the task thread and read by a worker background thread, so it must be a thread-safe queue (#57)
        internal ConcurrentQueue<ScheduleLog> logger = new ConcurrentQueue<ScheduleLog>();

        /// <summary>
        /// Whether it is running: 0 = no, 1 = yes. Interlocked keeps the check and the set atomic
        /// </summary>
        private int _isRunning = 0;

        /// <summary>
        /// Task id, set when the instance is created, for tracing in logs and other operations
        /// </summary>
        public Guid TaskId { get; set; }

        /// <summary>
        /// Custom configuration; a config file must be loaded before use
        /// </summary>
        public IConfigurationRoot Configuration { get; private set; }

        public CancellationToken CancellationToken { get; set; }

        /// <summary>
        /// Do initialization work here, such as loading your own config file
        /// </summary>
        /// <param name="context"></param>
        public virtual void Initialize()
        {
            ///TODO:
        }

        /// <summary>
        /// The task's run method, overridden by each concrete task
        /// </summary>
        public abstract void Run(TaskContext context);

        /// <summary>
        /// Any cleanup needed after the task stops
        /// </summary>
        public virtual void Dispose()
        {
            ///TODO:
        }

        /// <summary>
        /// Make sure the previous run has finished before starting the next one; otherwise skip this run
        /// </summary>
        internal void InnerRun(TaskContext context)
        {
            if (Interlocked.CompareExchange(ref _isRunning, 1, 0) != 0)
            {
                //The previous run has not finished; tell the caller this run is skipped
                throw new RunConflictException("上一次运行还没有结束，本次跳过");
            }
            try
            {
                Run(context);
            }
            finally
            {
                Interlocked.Exchange(ref _isRunning, 0);
            }
        }


        /// <summary>
        /// Set a custom json config file
        /// </summary>
        /// <param name="filePath">Relative path of the json file</param>
        protected void SetConfigurationFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !filePath.EndsWith(".json")) return;
            var builder = new ConfigurationBuilder()
             .SetBasePath($"{Directory.GetCurrentDirectory()}\\wwwroot\\plugins\\{TaskId.ToString()}\\".Replace('\\', Path.DirectorySeparatorChar))
             .AddJsonFile(filePath, optional: false, reloadOnChange: true);
            Configuration = builder.Build();
        }

        public ScheduleLog ReadLog()
        {
            return logger.TryDequeue(out ScheduleLog q) ? q : null;
        }
    }
}
