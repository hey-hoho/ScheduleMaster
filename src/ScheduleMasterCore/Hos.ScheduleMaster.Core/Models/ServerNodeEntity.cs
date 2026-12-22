using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;

namespace Hos.ScheduleMaster.Core.Models
{
    [Table("servernodes")]
    public class ServerNodeEntity : IEntity
    {
        /// <summary>
        /// Node name
        /// </summary>
        [Key]
        [MaxLength(100)]
        [Column("nodename")]
        public string NodeName { get; set; }

        /// <summary>
        /// Node type master/worker
        /// </summary>
        [Required]
        [Column("nodetype")]
        [MaxLength(20)]
        public string NodeType { get; set; }

        /// <summary>
        /// Machine name
        /// </summary>
        [Column("machinename")]
        [MaxLength(100)]
        public string MachineName { get; set; }

        /// <summary>
        /// Access protocol, http/https
        /// </summary>
        [Required]
        [Column("accessprotocol")]
        [MaxLength(20)]
        public string AccessProtocol { get; set; }

        /// <summary>
        /// Node host (IP + port)
        /// </summary>
        [Required]
        [Column("host")]
        [MaxLength(100)]
        public string Host { get; set; }

        /// <summary>
        /// Access secret, renewed each time the node is activated, used to authorize requests
        /// </summary>
        [Column("accesssecret")]
        [MaxLength(50)]
        public string AccessSecret { get; set; }

        /// <summary>
        /// Last update time
        /// </summary>
        [Column("lastupdatetime")]
        public DateTime? LastUpdateTime { get; set; }

        /// <summary>
        /// Node status, 0-offline, 1-idle, 2-running
        /// </summary>
        [Column("status")]
        public int Status { get; set; }

        /// <summary>
        /// Weight
        /// </summary>
        [Column("priority")]
        public int Priority { get; set; }

        /// <summary>
        /// For a worker node, the maximum number of concurrent Quartz jobs
        /// </summary>
        [Column("maxconcurrency")]
        public int MaxConcurrency { get; set; }
    }
}
