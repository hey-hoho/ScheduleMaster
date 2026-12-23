using Hos.ScheduleMaster.Core.EntityFramework;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Concurrent;
using System.Linq;

namespace Hos.ScheduleMaster.Core.Services
{
    /// <summary>
    /// Tells which workers are online by watching whether their heartbeat numbers go up.
    /// The time is measured with the clock of this process and never compared with a time from another machine or the database.
    /// The result is kept in memory only; nothing in servernodes says that a node is offline.
    /// </summary>
    [ServiceMapTo(typeof(NodeMonitor), Lifetime = ServiceLifetime.Singleton)]
    public class NodeMonitor
    {
        /// <summary>
        /// Seconds between two checks
        /// </summary>
        public const int CheckSeconds = 5;

        /// <summary>
        /// When no check succeeded for this long, the workers may have been cut off from the database too, so they get a full lease again
        /// </summary>
        private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(CheckSeconds * 3);

        private sealed record Seen(string InstanceId, long HeartbeatSeq, long Since, bool Lost);

        private readonly ConcurrentDictionary<string, Seen> _nodes = new ConcurrentDictionary<string, Seen>();

        private readonly TimeProvider _time;

        private long? _lastCheck;

        public NodeMonitor(TimeProvider time)
        {
            _time = time;
        }

        /// <summary>
        /// Whether a process holds the node and keeps renewing it. A node that has not been watched for a full lease yet counts as online.
        /// </summary>
        public bool IsOnline(ServerNodeEntity node)
        {
            if (string.IsNullOrEmpty(node.InstanceId)) return false;
            return !_nodes.TryGetValue(node.NodeName, out var seen) || !seen.Lost || !IsSame(seen, node);
        }

        /// <summary>
        /// The state to show for a node
        /// </summary>
        public NodeState GetState(ServerNodeEntity node)
        {
            bool running = node.Status == (int)NodeState.Running;
            //The master writes its own row and holds no lease
            if (node.NodeType == "master") return running ? NodeState.Running : NodeState.Offline;
            if (!IsOnline(node)) return NodeState.Offline;
            if (node.Status == (int)NodeState.Stopping) return NodeState.Stopping;
            if (node.DesiredState == (int)NodeState.Running) return running ? NodeState.Running : NodeState.Starting;
            return running ? NodeState.Resting : NodeState.Idle;
        }

        /// <summary>
        /// Read the heartbeats once. The task locks of a node that went offline are released.
        /// </summary>
        public void Check(SmDbContext db)
        {
            var rows = db.ServerNodes.AsNoTracking().Where(x => x.NodeType == "worker").ToList();
            long now = _time.GetTimestamp();
            bool gap = _lastCheck.HasValue && _time.GetElapsedTime(_lastCheck.Value, now) > MaxGap;
            foreach (var name in _nodes.Keys.Except(rows.Where(x => !string.IsNullOrEmpty(x.InstanceId)).Select(x => x.NodeName)).ToList())
            {
                _nodes.TryRemove(name, out _);
            }
            foreach (var row in rows.Where(x => !string.IsNullOrEmpty(x.InstanceId)))
            {
                _nodes.TryGetValue(row.NodeName, out var seen);
                if (seen == null || !IsSame(seen, row))
                {
                    _nodes[row.NodeName] = new Seen(row.InstanceId, row.HeartbeatSeq, now, false);
                    if (seen?.Lost == true) LogHelper.Info($"节点[{row.NodeName}]已恢复在线。");
                }
                else if (seen.Lost)
                {
                    continue;
                }
                else if (gap)
                {
                    _nodes[row.NodeName] = seen with { Since = now };
                }
                else if (_time.GetElapsedTime(seen.Since, now) >= TimeSpan.FromSeconds(row.LeaseSeconds))
                {
                    db.ReleaseLocks(row.InstanceId);
                    _nodes[row.NodeName] = seen with { Lost = true };
                    LogHelper.Warn($"节点[{row.NodeName}]超过{row.LeaseSeconds}秒没有心跳，已判定为下线。");
                }
            }
            _lastCheck = now;
        }

        private static bool IsSame(Seen seen, ServerNodeEntity node) => seen.InstanceId == node.InstanceId && seen.HeartbeatSeq == node.HeartbeatSeq;
    }
}
