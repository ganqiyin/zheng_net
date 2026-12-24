using System.Threading.RateLimiting;
using StackExchange.Redis;

/// <summary>
/// 基于 Redis 的固定窗口限流器（Lua 脚本原子执行 INCR + PEXPIRE + PTTL），
/// 用于多实例部署下共享登录限流额度。Redis 不可用时降级为进程内固定窗口限流。
/// </summary>
public sealed class RedisFixedWindowRateLimiter : RateLimiter
{
    private const string Script = @"
local current = redis.call('INCR', KEYS[1])
if current == 1 then
  redis.call('PEXPIRE', KEYS[1], ARGV[1])
end
local ttl = redis.call('PTTL', KEYS[1])
return {current, ttl}";

    private readonly IDatabase _redis;
    private readonly string _key;
    private readonly int _permitLimit;
    private readonly TimeSpan _window;
    private readonly FixedWindowRateLimiter _fallback;

    public RedisFixedWindowRateLimiter(IDatabase redis, string key, int permitLimit, TimeSpan window)
    {
        _redis = redis ?? throw new ArgumentNullException(nameof(redis));
        _key = key ?? throw new ArgumentNullException(nameof(key));
        _permitLimit = Math.Max(1, permitLimit);
        _window = window > TimeSpan.Zero ? window : TimeSpan.FromSeconds(60);
        _fallback = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = _permitLimit,
            Window = _window,
            QueueLimit = 0,
            AutoReplenishment = true
        });
    }

    protected override RateLimitLease AttemptAcquireCore(int permitCount)
    {
        if (permitCount <= 0) return new Lease(true, null);
        try
        {
            var result = (RedisResult[])_redis.ScriptEvaluate(
                Script,
                new RedisKey[] { _key },
                new RedisValue[] { (long)_window.TotalMilliseconds });
            var current = result.Length > 0 ? (long)result[0] : long.MaxValue;
            var ttlMs = result.Length > 1 ? (long)result[1] : -1;
            if (current <= _permitLimit) return new Lease(true, null);
            var retryAfter = ttlMs > 0 ? TimeSpan.FromMilliseconds(ttlMs) : _window;
            return new Lease(false, retryAfter);
        }
        catch
        {
            return _fallback.AttemptAcquire(permitCount);
        }
    }

    protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken)
        => ValueTask.FromResult(AttemptAcquireCore(permitCount));

    public override TimeSpan? IdleDuration => null;

    public override RateLimiterStatistics GetStatistics() => _fallback.GetStatistics();

    protected override void Dispose(bool disposing)
    {
        if (disposing) _fallback.Dispose();
        base.Dispose(disposing);
    }

    private sealed class Lease : RateLimitLease
    {
        private readonly TimeSpan? _retryAfter;

        public Lease(bool acquired, TimeSpan? retryAfter)
        {
            IsAcquired = acquired;
            _retryAfter = retryAfter;
        }

        public override bool IsAcquired { get; }

        public override IEnumerable<string> MetadataNames =>
            _retryAfter.HasValue ? new[] { MetadataName.RetryAfter.Name } : Array.Empty<string>();

        public override bool TryGetMetadata(string metadataName, out object metadata)
        {
            if (_retryAfter.HasValue && metadataName == MetadataName.RetryAfter.Name)
            {
                metadata = _retryAfter.Value;
                return true;
            }
            metadata = null;
            return false;
        }
    }
}
