using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;

namespace Hos.ScheduleMaster.Core.Models
{
    [Table("scheduletraces")]
    public class ScheduleTraceEntity : IEntity
    {
        [Key]
        [Column("traceid")]
        public Guid TraceId { get; set; }

        [Column("scheduleid")]
        public Guid ScheduleId { get; set; }

        /// <summary>
        /// Node that ran the task
        /// </summary>
        [Column("node")]
        [MaxLength(100)]
        public string Node { get; set; }

        /// <summary>
        /// Start time
        /// </summary>
        [Column("starttime")]
        public DateTime StartTime { get; set; }

        /// <summary>
        /// End time
        /// </summary>
        [Column("endtime")]
        public DateTime EndTime { get; set; }

        /// <summary>
        /// Elapsed time in seconds
        /// </summary>
        [Column("elapsedtime")]
        public double ElapsedTime { get; set; }

        /// <summary>
        /// Run result 0-none 1-succeeded 2-failed 3-cancelled by mutual exclusion 
        /// </summary>
        [Column("result")]
        public int Result { get; set; }

        /// <summary>
        /// What started the run, see <see cref="ScheduleTriggerType"/>
        /// </summary>
        [Column("triggertype")]
        public int TriggerType { get; set; }

        /// <summary>
        /// The task that triggered this one
        /// </summary>
        [Column("triggerid")]
        public Guid? TriggerId { get; set; }

        /// <summary>
        /// Title of the task that triggered this one, or the user who ran it by hand
        /// </summary>
        [Column("triggername")]
        [MaxLength(100)]
        public string TriggerName { get; set; }

    }

    /// <summary>
    /// What started a run
    /// </summary>
    public enum ScheduleTriggerType
    {
        /// <summary>
        /// Runs recorded before version 3.0.0
        /// </summary>
        [Description("没有记录")]
        Unknown = 0,

        /// <summary>
        /// The plan of the task
        /// </summary>
        [Description("定时")]
        Plan = 1,

        /// <summary>
        /// Somebody ran it once
        /// </summary>
        [Description("手动")]
        Manual = 2,

        /// <summary>
        /// Another task that succeeded
        /// </summary>
        [Description("前置任务")]
        Task = 3
    }

    /// <summary>
    /// Who or what started a run
    /// </summary>
    public record RunTrigger(ScheduleTriggerType Type, string Name = null, Guid? Id = null);

    /// <summary>
    /// Task run result
    /// </summary>
    public enum ScheduleRunResult
    {
        /// <summary>
        /// No result
        /// </summary>
        [Description("无结果")]
        Null = 0,

        /// <summary>
        /// Succeeded
        /// </summary>
        [Description("运行成功")]
        Success = 1,

        /// <summary>
        /// Failed
        /// </summary>
        [Description("运行失败")]
        Failed = 2,

        /// <summary>
        /// Cancelled by mutual exclusion
        /// </summary>
        [Description("互斥取消")]
        Conflict = 3,

        /// <summary>
        /// Did not run, because it could not start in time. The start time is the planned one, and one record may stand for several runs in a row.
        /// </summary>
        [Description("错过")]
        Missed = 4

    }
}
