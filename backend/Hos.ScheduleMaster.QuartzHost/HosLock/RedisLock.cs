using Hos.ScheduleMaster.Core.Log;
using StackExchange.Redis;

namespace Hos.ScheduleMaster.QuartzHost.HosLock
{
    /// <summary>
    /// Task lock on Redis, with the same rules as <see cref="DatabaseLock"/>:
    /// the lock is free or already held by this process (left by a failed release, see #50), and it is kept one more second after the run.
    /// Unlike the database lock it expires on its own, so a worker that crashes cannot keep a task from running;
    /// while a task runs the lock is renewed so that it does not expire under it.
    /// </summary>
    public class RedisLock : IHosLock
    {
        /// <summary>
        /// How long the lock is kept after the run, so that a worker whose trigger fires a moment later does not run the same fire again
        /// </summary>
        internal const int ReleaseDelayMilliseconds = 1000;

        //KEYS[1] lock key, ARGV[1] owner, ARGV[2] expiry in ms
        private const string AcquireScript = @"
local owner = redis.call('GET', KEYS[1])
if owner == false or owner == ARGV[1] then
    redis.call('SET', KEYS[1], ARGV[1], 'PX', ARGV[2])
    return 1
end
return 0";

        //Change the expiry only while this process still holds the lock
        private const string ExpireScript = @"
if redis.call('GET', KEYS[1]) == ARGV[1] then
    return redis.call('PEXPIRE', KEYS[1], ARGV[2])
end
return 0";

        private readonly IConnectionMultiplexer _redis;
        private readonly RedisLockSetting _setting;
        private readonly Lease.NodeLease _lease;
        private readonly object _sync = new object();

        private RedisKey _key;
        private string _owner;
        private bool _isLocked;
        private Timer _renewTimer;

        public RedisLock(IConnectionMultiplexer redis, LockSetting setting, Lease.NodeLease lease)
        {
            _redis = redis;
            _lease = lease;
            _setting = setting.Redis;
        }

        private int ExpiryMilliseconds => _setting.ExpirySeconds * 1000;

        public bool TryGetLock(string key)
        {
            _key = _setting.KeyPrefix + key;
            _owner = _lease.InstanceId;
            if (_owner == null) return false;
            RedisResult result;
            try
            {
                result = _redis.GetDatabase().ScriptEvaluate(AcquireScript, new[] { _key }, new RedisValue[] { _owner, ExpiryMilliseconds });
            }
            catch (Exception ex) when (ex is RedisException || ex is TimeoutException)
            {
                //Without Redis no worker can get the lock, so no worker runs this fire; say why in the task's log
                string message = $"无法连接Redis获取任务锁，本次不运行：{ex.Message}";
                if (Guid.TryParse(key, out Guid sid)) LogHelper.Warn(message, sid);
                else LogHelper.Warn(message);
                return false;
            }
            lock (_sync)
            {
                _isLocked = (int)result == 1;
                if (_isLocked)
                {
                    int interval = Math.Max(ExpiryMilliseconds / 3, 100);
                    _renewTimer = new Timer(_ => Renew(), null, interval, interval);
                }
            }
            return _isLocked;
        }

        private void Renew()
        {
            lock (_sync)
            {
                //Released in the meantime: renewing now would keep the lock for a whole expiry period after the run
                if (!_isLocked) return;
                try
                {
                    if (!SetExpiry(ExpiryMilliseconds))
                    {
                        LogHelper.Warn($"任务锁{_key}已不属于当前节点，无法续期。");
                    }
                }
                catch (Exception ex)
                {
                    //Try again at the next renewal; the lock lasts until it expires
                    LogHelper.Warn($"任务锁{_key}续期失败：{ex.Message}");
                }
            }
        }

        private bool SetExpiry(int milliseconds)
        {
            var result = _redis.GetDatabase().ScriptEvaluate(ExpireScript, new[] { _key }, new RedisValue[] { _owner, milliseconds });
            return (int)result == 1;
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (!_isLocked) return;
                _isLocked = false;
                _renewTimer?.Dispose();
                _renewTimer = null;
                try
                {
                    SetExpiry(ReleaseDelayMilliseconds);
                }
                catch (Exception ex)
                {
                    //The lock expires on its own
                    LogHelper.Warn($"任务锁{_key}释放失败：{ex.Message}");
                }
            }
        }
    }
}
