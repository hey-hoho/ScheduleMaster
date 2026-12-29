using Hos.ScheduleMaster.Core;
using Hos.ScheduleMaster.Core.Common;
using Hos.ScheduleMaster.Core.EntityFramework;
using Hos.ScheduleMaster.Core.Log;
using Hos.ScheduleMaster.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Hos.ScheduleMaster.QuartzHost.Lease
{
    /// <summary>
    /// The right of this process to act as the node named in its configuration, held in the node's row in servernodes.
    /// Only one process can hold a name. The holder raises the heartbeat number of the row; a process that wants the name
    /// may take it once it has seen the number stand still for a whole lease. Times are measured with the clock of the
    /// process itself, so the clocks of the machines and the database do not have to agree.
    /// </summary>
    public class NodeLease
    {
        private sealed record Holder(string InstanceId, long HeartbeatSeq, long Since);

        private readonly Func<SmDbContext> _createContext;
        private readonly LeaseSetting _setting;
        private readonly TimeProvider _time;
        //Heartbeats come from more than one place, and an older one must not finish after a newer one
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

        private Holder _other;
        private string _warnedAbout;
        private volatile Grant _grant;

        private sealed class Grant
        {
            public string InstanceId;
            public string Secret;
            public long RenewedAt;
        }

        public NodeLease(Func<SmDbContext> createContext, LeaseSetting setting, TimeProvider time)
        {
            _createContext = createContext;
            _setting = setting;
            _time = time;
        }

        /// <summary>
        /// Id of this process as the holder of the node, null while it does not hold it. It owns the task locks.
        /// </summary>
        public string InstanceId => _grant?.InstanceId;

        /// <summary>
        /// The key the master has to send, null while the node is not held
        /// </summary>
        public string Secret => _grant?.Secret;

        /// <summary>
        /// Whether this process holds the node, as far as it knows
        /// </summary>
        public bool IsHeld => _grant != null;

        /// <summary>
        /// Whether tasks may run: the node is held, and the last heartbeat is recent enough that nobody can have taken it over
        /// </summary>
        public bool IsValid
        {
            get
            {
                var grant = _grant;
                return grant != null && _time.GetElapsedTime(Interlocked.Read(ref grant.RenewedAt)) < _setting.FenceAfter;
            }
        }

        /// <summary>
        /// Try once to take the node. While another process holds it, call this again every few seconds:
        /// it succeeds when that process has released the node or its heartbeat has stood still for a whole lease.
        /// </summary>
        public async Task<bool> TryAcquire(CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                using var db = _createContext();
                var node = ConfigurationCache.NodeSetting;
                var row = await db.ServerNodes.AsNoTracking().FirstOrDefaultAsync(x => x.NodeName == node.IdentityName, cancellationToken);
                var grant = new Grant { InstanceId = Guid.NewGuid().ToString("n"), Secret = Guid.NewGuid().ToString("n"), RenewedAt = _time.GetTimestamp() };
                if (row == null)
                {
                    if (!await Insert(db, grant, cancellationToken)) return false;
                }
                else
                {
                    if (row.NodeType == "master") throw new InvalidOperationException($"The node name {node.IdentityName} belongs to a master, set another NodeSetting:IdentityName.");
                    if (!string.IsNullOrEmpty(row.InstanceId) && !HasExpired(row)) return false;
                    using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                    if (!await Take(db, row, grant, cancellationToken)) return false;
                    //The locks of the process that held the node before; versions before 3.0 used the node name as the owner
                    db.ReleaseLocks(row.InstanceId ?? row.NodeName, row.NodeName);
                    await transaction.CommitAsync(cancellationToken);
                }
                _other = null;
                _warnedAbout = null;
                _grant = grant;
                return true;
            }
            catch
            {
                //Without the database the other process could not send a heartbeat either, so watch it for a whole lease again
                _other = null;
                throw;
            }
            finally
            {
                _gate.Release();
            }
        }

        private bool HasExpired(ServerNodeEntity row)
        {
            if (_other != null && _other.InstanceId == row.InstanceId && _other.HeartbeatSeq == row.HeartbeatSeq)
            {
                return _time.GetElapsedTime(_other.Since) >= TimeSpan.FromSeconds(row.LeaseSeconds);
            }
            if (_other?.InstanceId == row.InstanceId && _warnedAbout != row.InstanceId)
            {
                _warnedAbout = row.InstanceId;
                string message = $"节点名[{row.NodeName}]正在被另一个进程使用（{row.MachineName}，{row.Host}），等它退出后才能加入。请给每个worker设置不同的IdentityName。";
                LogHelper.Warn(message);
                Console.Error.WriteLine($"[ScheduleMaster] node name {row.NodeName} is in use by another process ({row.MachineName}, {row.Host}); waiting for it to exit. Give every worker its own IdentityName.");
            }
            _other = new Holder(row.InstanceId, row.HeartbeatSeq, _time.GetTimestamp());
            return false;
        }

        private async Task<bool> Insert(SmDbContext db, Grant grant, CancellationToken cancellationToken)
        {
            var node = ConfigurationCache.NodeSetting;
            db.ServerNodes.Add(new ServerNodeEntity
            {
                NodeName = node.IdentityName,
                NodeType = node.Role,
                MachineName = node.MachineName,
                MachineId = HostInfo.Id,
                StartTime = HostInfo.StartTime,
                AccessProtocol = node.Protocol,
                Host = $"{node.IP}:{node.Port}",
                AccessSecret = grant.Secret,
                LastUpdateTime = DateTime.Now,
                Status = (int)NodeState.Idle,
                Priority = node.Priority,
                MaxConcurrency = node.MaxConcurrency,
                DesiredState = (int)(AppCommandResolver.IsAutoRegister() ? NodeState.Running : NodeState.Idle),
                InstanceId = grant.InstanceId,
                HeartbeatSeq = 1,
                LeaseSeconds = _setting.LeaseSeconds
            });
            try
            {
                return await db.SaveChangesAsync(cancellationToken) > 0;
            }
            catch (DbUpdateException)
            {
                //Another process with the same name may have been faster; anything else fails again at the next try
                db.ChangeTracker.Clear();
                if (await db.ServerNodes.AnyAsync(x => x.NodeName == node.IdentityName, cancellationToken)) return false;
                throw;
            }
        }

        /// <summary>
        /// Take the row only if it is still as it was read. The weight and the desired state belong to the master and stay.
        /// </summary>
        private async Task<bool> Take(SmDbContext db, ServerNodeEntity seen, Grant grant, CancellationToken cancellationToken)
        {
            var node = ConfigurationCache.NodeSetting;
            string host = $"{node.IP}:{node.Port}";
            DateTime? now = DateTime.Now;
            return await db.ServerNodes
                .Where(x => x.NodeName == seen.NodeName && x.HeartbeatSeq == seen.HeartbeatSeq && x.InstanceId == seen.InstanceId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.InstanceId, grant.InstanceId)
                    .SetProperty(x => x.AccessSecret, grant.Secret)
                    .SetProperty(x => x.HeartbeatSeq, x => x.HeartbeatSeq + 1)
                    .SetProperty(x => x.LeaseSeconds, _setting.LeaseSeconds)
                    .SetProperty(x => x.Status, (int)NodeState.Idle)
                    .SetProperty(x => x.LastUpdateTime, now)
                    .SetProperty(x => x.NodeType, node.Role)
                    .SetProperty(x => x.MachineName, node.MachineName)
                    .SetProperty(x => x.MachineId, HostInfo.Id)
                    .SetProperty(x => x.StartTime, HostInfo.StartTime)
                    .SetProperty(x => x.AccessProtocol, node.Protocol)
                    .SetProperty(x => x.Host, host)
                    .SetProperty(x => x.MaxConcurrency, node.MaxConcurrency), cancellationToken) > 0;
        }

        /// <summary>
        /// Send a heartbeat with the current state
        /// </summary>
        /// <returns>Whether the node is still held; false when another process took it or it was deleted</returns>
        public async Task<bool> Renew(NodeState state, CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                var grant = _grant;
                if (grant == null) return false;
                //The lease counts from the start of the heartbeat: if the database answers late, that time must not be added to it
                long started = _time.GetTimestamp();
                DateTime? now = DateTime.Now;
                string name = ConfigurationCache.NodeSetting.IdentityName;
                using var db = _createContext();
                int updated = await db.ServerNodes
                    .Where(x => x.NodeName == name && x.InstanceId == grant.InstanceId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.HeartbeatSeq, x => x.HeartbeatSeq + 1)
                        .SetProperty(x => x.Status, (int)state)
                        .SetProperty(x => x.LastUpdateTime, now), cancellationToken);
                if (updated == 0)
                {
                    _grant = null;
                    return false;
                }
                Interlocked.Exchange(ref grant.RenewedAt, started);
                return true;
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>
        /// The state the administrator wants the node to be in
        /// </summary>
        public async Task<NodeState> ReadDesiredState(CancellationToken cancellationToken = default)
        {
            string name = ConfigurationCache.NodeSetting.IdentityName;
            using var db = _createContext();
            int desired = await db.ServerNodes.Where(x => x.NodeName == name).Select(x => x.DesiredState).FirstOrDefaultAsync(cancellationToken);
            return desired == (int)NodeState.Running ? NodeState.Running : NodeState.Idle;
        }

        /// <summary>
        /// Give the node and all task locks back, so that the next process does not have to wait for the lease to end
        /// </summary>
        public async Task Release()
        {
            await _gate.WaitAsync();
            try
            {
                var grant = _grant;
                if (grant == null) return;
                _grant = null;
                string name = ConfigurationCache.NodeSetting.IdentityName;
                using var db = _createContext();
                db.ReleaseLocks(grant.InstanceId);
                await db.ServerNodes
                    .Where(x => x.NodeName == name && x.InstanceId == grant.InstanceId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.InstanceId, (string)null)
                        .SetProperty(x => x.AccessSecret, (string)null)
                        .SetProperty(x => x.Status, (int)NodeState.Offline));
            }
            finally
            {
                _gate.Release();
            }
        }
    }
}
