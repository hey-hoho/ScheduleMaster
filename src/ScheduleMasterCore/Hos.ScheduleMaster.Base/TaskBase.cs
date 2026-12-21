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
    /// 任务抽象基类，要加入的任务必须继承此类
    /// by hoho
    /// </summary>
    public abstract class TaskBase : MarshalByRefObject, IDisposable
    {
        //任务线程写入、worker后台线程读取，必须使用线程安全的队列（#57）
        internal ConcurrentQueue<ScheduleLog> logger = new ConcurrentQueue<ScheduleLog>();

        /// <summary>
        /// 是否正在运行，0-否 1-是，使用Interlocked保证判断和设置是原子操作
        /// </summary>
        private int _isRunning = 0;

        /// <summary>
        /// 任务id，创建实例时赋值，方便写log或其他操作时跟踪
        /// </summary>
        public Guid TaskId { get; set; }

        /// <summary>
        /// 自定义配置信息，使用前必须加载过配置文件
        /// </summary>
        public IConfigurationRoot Configuration { get; private set; }

        public CancellationToken CancellationToken { get; set; }

        /// <summary>
        /// 这里可以执行一些初始化操作，比如加载自己的配置文件
        /// </summary>
        /// <param name="context"></param>
        public virtual void Initialize()
        {
            ///TODO:
        }

        /// <summary>
        /// 任务执行的方法，由具体任务去重写实现
        /// </summary>
        public abstract void Run(TaskContext context);

        /// <summary>
        /// 停止任务后可能需要的处理
        /// </summary>
        public virtual void Dispose()
        {
            ///TODO:
        }

        /// <summary>
        /// 保证前一次运行完才开始下一次，否则就跳过本次执行
        /// </summary>
        internal void InnerRun(TaskContext context)
        {
            if (Interlocked.CompareExchange(ref _isRunning, 1, 0) != 0)
            {
                //上一次还没运行完，通知调用方本次被跳过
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
        /// 设置自定义json配置文件
        /// </summary>
        /// <param name="filePath">json文件的相对地址</param>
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
