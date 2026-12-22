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

    }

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
        Conflict = 3

    }
}
