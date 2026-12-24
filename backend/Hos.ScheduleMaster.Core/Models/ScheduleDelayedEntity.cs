using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;

namespace Hos.ScheduleMaster.Core.Models
{
    [Table("scheduledelayeds")]
    public class ScheduleDelayedEntity : IEntity
    {
        public ScheduleDelayedEntity()
        {
            this.Id = Guid.NewGuid();
        }

        /// <summary>
        /// Task id
        /// </summary>
        [Key]
        [Column("id")]
        public Guid Id { get; set; }

        /// <summary>
        /// Source application
        /// </summary>
        [Required, MaxLength(50)]
        [Column("sourceapp")]
        public string SourceApp { get; set; }

        /// <summary>
        /// Topic, used to group tasks
        /// </summary>
        [Required, MaxLength(100)]
        [Column("topic")]
        public string Topic { get; set; }

        /// <summary>
        /// Key, used to track the task
        /// </summary>
        [Required, MaxLength(100)]
        [Column("contentkey")]
        public string ContentKey { get; set; }

        /// <summary>
        /// Delay in seconds
        /// </summary>
        [Required]
        [Column("delaytimespan")]
        public int DelayTimeSpan { get; set; }

        /// <summary>
        /// Absolute time to run at
        /// </summary>
        [Required]
        [Column("delayabsolutetime")]
        public DateTime DelayAbsoluteTime { get; set; }

        /// <summary>
        /// Time the task was created
        /// </summary>
        [Column("createtime")]
        public DateTime CreateTime { get; set; }

        /// <summary>
        /// User name of the creator
        /// </summary>
        [MaxLength(50)]
        [Column("createusername")]
        public string CreateUserName { get; set; }

        /// <summary>
        /// When it is to run next, also after a reset or a failed run. While a node runs it, the time when another node may take it over.
        /// Null for tasks that were started before version 3.0.0.
        /// </summary>
        [Column("duetime")]
        public DateTime? DueTime { get; set; }

        /// <summary>
        /// How long a node may take to run it. If there is no result by then, the node has stopped.
        /// </summary>
        public static readonly TimeSpan ClaimTime = TimeSpan.FromMinutes(3);

        /// <summary>
        /// Whether a node has claimed it and not saved a result yet
        /// </summary>
        public bool IsClaimed() => Status == (int)ScheduleDelayStatus.Ready && ExecuteTime.HasValue && DueTime == ExecuteTime + ClaimTime;

        /// <summary>
        /// Every database gives back whole seconds unchanged, which comparing with a saved time needs
        /// </summary>
        public static DateTime WholeSeconds(DateTime time) => new DateTime(time.Ticks - time.Ticks % TimeSpan.TicksPerSecond, time.Kind);

        /// <summary>
        /// Last run time
        /// </summary>
        [Column("executetime")]
        public DateTime? ExecuteTime { get; set; }

        /// <summary>
        /// Time of the successful run
        /// </summary>
        [Column("finishtime")]
        public DateTime? FinishTime { get; set; }

        /// <summary>
        /// Task status 0-cancelled 1-created 2-ready 3-succeeded 4-error
        /// </summary>
        [Column("status")]
        public int Status { get; set; }

        /// <summary>
        /// Number of retries after failure
        /// </summary>
        [Column("failedretrys")]
        public int FailedRetrys { get; set; }

        /// <summary>
        /// Remark
        /// </summary>
        [MaxLength(255)]
        [Column("remark")]
        public string Remark { get; set; }

        /// <summary>
        /// Callback URL
        /// </summary>
        [Required, MaxLength(255)]
        [Column("notifyurl")]
        public string NotifyUrl { get; set; }

        /// <summary>
        /// Content type of the callback
        /// </summary>
        [Required, MaxLength(50)]
        [Column("notifydatatype")]
        public string NotifyDataType { get; set; }

        /// <summary>
        /// Callback data
        /// </summary>
        [Required, MaxLength(1000)]
        [Column("notifybody")]
        public string NotifyBody { get; set; }

    }

    /// <summary>
    /// Delayed task status
    /// </summary>
    public enum ScheduleDelayStatus
    {
        /// <summary>
        /// Cancelled
        /// </summary>
        [Description("已作废")]
        Deleted = 0,

        /// <summary>
        /// Created
        /// </summary>
        [Description("已创建")]
        Created = 1,

        /// <summary>
        /// Ready
        /// </summary>
        [Description("已就绪")]
        Ready = 2,

        /// <summary>
        /// Succeeded
        /// </summary>
        [Description("执行成功")]
        Successed = 3,

        /// <summary>
        /// Error
        /// </summary>
        [Description("异常")]
        Failed = 4
    }
}
