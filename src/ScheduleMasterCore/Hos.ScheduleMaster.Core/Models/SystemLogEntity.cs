using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;

namespace Hos.ScheduleMaster.Core.Models
{
    [Table("systemlogs")]
    public class SystemLogEntity : IEntity
    {
        public SystemLogEntity()
        {
            //this.ScheduleId = Guid.NewGuid();//0 means a system log
            CreateTime = DateTime.Now;
        }

        [Key]
        [Column("id")]
        public int Id { get; set; }

        /// <summary>
        /// Log category
        /// </summary>
        [Required]
        [Column("category")]
        public int Category { get; set; }

        /// <summary>
        /// Log message
        /// </summary>
        [Required]
        [Column("message")]
        public string Message { get; set; }

        /// <summary>
        /// Stack trace
        /// </summary>
        [Column("stacktrace")]
        public string StackTrace { get; set; }

        /// <summary>
        /// Task id
        /// </summary>
        [Column("scheduleid")]
        public Guid? ScheduleId { get; set; }

        /// <summary>
        /// Node that wrote the log
        /// </summary>
        [Column("node")]
        [MaxLength(100)]
        public string Node { get; set; }

        /// <summary>
        /// Task run trace
        /// </summary>
        [Column("traceid")]
        public Guid? TraceId { get; set; }

        /// <summary>
        /// Creation time
        /// </summary>
        [Column("createtime")]
        public DateTime CreateTime { get; set; }
    }

    /// <summary>
    /// Log categories
    /// </summary>
    public enum LogCategory
    {
        /// <summary>
        /// Information
        /// </summary>
        Info = 1,

        /// <summary>
        /// Warning
        /// </summary>
        Warn = 2,

        /// <summary>
        /// Error
        /// </summary>
        Error = 3
    }
}
