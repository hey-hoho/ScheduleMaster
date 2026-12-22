using Hos.ScheduleMaster.Base.Dto;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace Hos.ScheduleMaster.Base
{
    /// <summary>
    /// Context of a running task
    /// </summary>
    public class TaskContext
    {
        private readonly TaskBase _instance;

        public TaskContext(TaskBase instance)
        {
            _instance = instance;
        }

        /// <summary>
        /// The node it runs on
        /// </summary>
        public string Node { private get; set; }

        /// <summary>
        /// Run trace
        /// </summary>
        public Guid TraceId { private get; set; }

        /// <summary>
        /// Custom parameters
        /// </summary>
        public Dictionary<string, object> ParamsDict { private get; set; }

        /// <summary>
        /// Result of the preceding task
        /// </summary>
        public object PreviousResult { get; set; }

        /// <summary>
        /// Result returned by this run
        /// </summary>
        public object Result { get; set; }

        /// <summary>
        /// Get a custom parameter field
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="name"></param>
        /// <returns></returns>
        public T GetArgument<T>(string name)
        {
            if (ParamsDict == null)
            {
                return default;
            }
            try
            {
                object value;
                ParamsDict.TryGetValue(name, out value);
                return (T)Convert.ChangeType(value, typeof(T));
            }
            catch (Exception ex)
            {
                return default;
            }
        }

        /// <summary>
        /// Run the task
        /// </summary>
        public void InstanceRun()
        {
            _instance.InnerRun(this);
        }

        /// <summary>
        /// Write a log entry
        /// </summary>
        /// <param name="message"></param>
        /// <param name="type"></param>
        public void WriteLog(string message, LogCategory type = LogCategory.Info)
        {
            _instance.logger.Enqueue(new ScheduleLog
            {
                Category = (int)type,
                Message = message,
                CreateTime = DateTime.Now,
                ScheduleId = _instance.TaskId,
                Node = Node,
                TraceId = TraceId
            });
        }

        /// <summary>
        /// Log an exception
        /// </summary>
        /// <param name="ex"></param>
        public void WriteError(Exception ex)
        {
            _instance.logger.Enqueue(new ScheduleLog
            {
                Category = (int)LogCategory.Error,
                Message = ex.Message,
                StackTrace = ex.StackTrace,
                CreateTime = DateTime.Now,
                ScheduleId = _instance.TaskId,
                Node = Node,
                TraceId = TraceId
            });
        }

    }
}
