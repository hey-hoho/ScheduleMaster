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
        /// Machine id, in a container the container id, see <see cref="Common.HostInfo"/>
        /// </summary>
        [Column("machineid")]
        [MaxLength(64)]
        public string MachineId { get; set; }

        /// <summary>
        /// When the process that holds the node started, only for display
        /// </summary>
        [Column("starttime")]
        public DateTime? StartTime { get; set; }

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
        /// Access secret, renewed each time a process takes the node, used to authorize requests
        /// </summary>
        [Column("accesssecret")]
        [MaxLength(50)]
        public string AccessSecret { get; set; }

        /// <summary>
        /// Time of the last heartbeat, only for display
        /// </summary>
        [Column("lastupdatetime")]
        public DateTime? LastUpdateTime { get; set; }

        /// <summary>
        /// What the node is doing, written by the node itself: 0-not running, 1-idle, 2-running, 3-stopping.
        /// A node that crashed keeps its last value, so ask NodeMonitor for the state to act on or show.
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

        /// <summary>
        /// State the administrator wants the node to be in, 1-idle, 2-running
        /// </summary>
        [Column("desiredstate")]
        public int DesiredState { get; set; } = 2;

        /// <summary>
        /// Id of the process that holds the node name, null when no process does
        /// </summary>
        [Column("instanceid")]
        [MaxLength(32)]
        public string InstanceId { get; set; }

        /// <summary>
        /// Goes up with every heartbeat; a node whose value stops changing is offline
        /// </summary>
        [Column("heartbeatseq")]
        public long HeartbeatSeq { get; set; }

        /// <summary>
        /// Seconds without a heartbeat after which the node counts as offline and its name can be taken over
        /// </summary>
        [Column("leaseseconds")]
        public int LeaseSeconds { get; set; } = 30;
    }

    /// <summary>
    /// State of a node. The first four are the values of the status column; the others also depend on what the administrator wants.
    /// </summary>
    public enum NodeState
    {
        /// <summary>
        /// No process holds the node, or it stopped sending heartbeats
        /// </summary>
        Offline = 0,

        /// <summary>
        /// Online but takes no tasks
        /// </summary>
        Idle = 1,

        /// <summary>
        /// Online and takes tasks
        /// </summary>
        Running = 2,

        /// <summary>
        /// The process is exiting and waits for its running tasks
        /// </summary>
        Stopping = 3,

        /// <summary>
        /// Should run but has not started scheduling yet
        /// </summary>
        Starting = 4,

        /// <summary>
        /// Should be idle but still waits for its running tasks
        /// </summary>
        Resting = 5
    }
}
