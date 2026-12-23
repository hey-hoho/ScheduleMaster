using Hos.ScheduleMaster.Core.Dto;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;

namespace Hos.ScheduleMaster.Core.Models
{
    [Table("schedules")]
    public class ScheduleEntity : IEntity
    {
        public ScheduleEntity()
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
        /// Task name
        /// </summary>
        [Required, MaxLength(100)]
        [Column("title")]
        public string Title { get; set; }

        /// <summary>
        /// Task type
        /// </summary>
        [Required]
        [Column("metatype")]
        public int MetaType { get; set; }

        /// <summary>
        /// Task description
        /// </summary>
        [MaxLength(500)]
        [Column("remark")]
        public string Remark { get; set; }

        /// <summary>
        /// Whether the task runs on a schedule
        /// </summary>
        [Required]
        [Column("runloop")]
        public bool RunLoop { get; set; }

        /// <summary>
        /// Cron expression
        /// </summary>
        [MaxLength(50)]
        [Column("cronexpression")]
        public string CronExpression { get; set; }

        /// <summary>
        /// Assembly that contains the task
        /// </summary>
        [MaxLength(200)]
        [Column("assemblyname")]
        public string AssemblyName { get; set; }

        /// <summary>
        /// Class of the task
        /// </summary>
        [MaxLength(200)]
        [Column("classname")]
        public string ClassName { get; set; }

        /// <summary>
        /// Custom parameters (JSON)
        /// </summary>
        [Column("customparamsjson")]
        public string CustomParamsJson { get; set; }

        /// <summary>
        /// Task status
        /// </summary>
        [Required]
        [Column("status")]
        public int Status { get; set; }

        /// <summary>
        /// Start date
        /// </summary>
        [Column("startdate")]
        public DateTime? StartDate { get; set; }

        /// <summary>
        /// End date
        /// </summary>
        [Column("enddate")]
        public DateTime? EndDate { get; set; }

        /// <summary>
        /// Creation time
        /// </summary>
        [Column("createtime")]
        public DateTime CreateTime { get; set; }

        /// <summary>
        /// Creator id
        /// </summary>
        [Column("createuserid")]
        public int CreateUserId { get; set; }

        /// <summary>
        /// Creator user name
        /// </summary>
        [Column("createusername")]
        [MaxLength(50)]
        public string CreateUserName { get; set; }

        /// <summary>
        /// Last run time
        /// </summary>
        [Column("lastruntime")]
        public DateTime? LastRunTime { get; set; }

        /// <summary>
        /// Next run time
        /// </summary>
        [Column("nextruntime")]
        public DateTime? NextRunTime { get; set; }

        /// <summary>
        /// Total number of successful runs
        /// </summary>
        [Column("totalruncount")]
        public int TotalRunCount { get; set; }

        /// <summary>
        /// Goes up each time the task is started, so that a worker can tell that the instance it loaded is out of date
        /// </summary>
        [Column("generation")]
        public long Generation { get; set; }


    }


    /// <summary>
    /// Task status
    /// </summary>
    public enum ScheduleStatus
    {
        /// <summary>
        /// Deleted
        /// </summary>
        [Description("已删除")]
        Deleted = -1,

        /// <summary>
        /// Stopped
        /// </summary>
        [Description("已停止")]
        Stop = 0,

        /// <summary>
        /// Running
        /// </summary>
        [Description("运行中")]
        Running = 1,

        /// <summary>
        /// Paused
        /// </summary>
        [Description("已暂停")]
        Paused = 2

    }

    /// <summary>
    /// Task type
    /// </summary>
    public enum ScheduleMetaType
    {
        /// <summary>
        /// Assembly task
        /// </summary>
        [Description("程序集任务")]
        Assembly =1,

        /// <summary>
        /// HTTP task
        /// </summary>
        [Description("HTTP任务")]
        Http =2
    }
}
