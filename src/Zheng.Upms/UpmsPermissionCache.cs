using System.Collections.Concurrent;
using System.Text.Json;
using StackExchange.Redis;

namespace Zheng.Upms;

/// <summary>
/// 用户权限/角色查询缓存（对应原项目 UpmsApiService 的 ...ByCache 方法）。
/// TTL 由 Zheng:Upms:PermissionCacheSeconds 配置，默认 60 秒，0 表示关闭缓存。
/// 未提供 Redis 连接时使用进程内缓存；提供 IConnectionMultiplexer 时使用 Redis 分布式缓存
/// （通过版本号键实现跨实例失效：Clear 递增版本号，旧版本键按 TTL 自动过期）。
/// RBAC 写操作（用户角色、角色权限、用户权限、用户/角色/权限增删改）会主动清空缓存。
/// </summary>
public class UpmsPermissionCache
{
    private sealed class Entry
    {
        public object Value { get; init; }
        public DateTimeOffset ExpiresAt { get; init; }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly ConcurrentDictionary<string, Entry> _entries = new();
    private readonly TimeSpan _ttl;
    private readonly IDatabase _redis;
    private readonly string _prefix;

    public UpmsPermissionCache(int ttlSeconds = 60) : this(ttlSeconds, null, null)
    {
    }

    public UpmsPermissionCache(int ttlSeconds, IConnectionMultiplexer redis, string keyPrefix = null)
    {
        _ttl = TimeSpan.FromSeconds(Math.Max(0, ttlSeconds));
        _redis = redis?.GetDatabase();
        _prefix = string.IsNullOrWhiteSpace(keyPrefix) ? "zheng:upms:perm:" : keyPrefix;
    }

    public bool Enabled => _ttl > TimeSpan.Zero;

    /// <summary>是否启用 Redis 分布式缓存。</summary>
    public bool Distributed => _redis != null;

    /// <summary>仅本地缓存条目数；Redis 模式下用于计数无意义。</summary>
    public int Count => _entries.Count;

    private string VersionKey => _prefix + "version";

    private string ResolveRedisKey(string key)
    {
        var version = _redis.StringGet(VersionKey);
        if (version.IsNullOrEmpty)
        {
            _redis.StringSet(VersionKey, "1", when: When.NotExists);
            version = _redis.StringGet(VersionKey);
        }
        return _prefix + version + ":" + key;
    }

    public bool TryGet<T>(string key, out T value)
    {
        value = default;
        if (!Enabled || string.IsNullOrEmpty(key)) return false;
        if (_redis != null)
        {
            try
            {
                var raw = _redis.StringGet(ResolveRedisKey(key));
                if (!raw.IsNullOrEmpty)
                {
                    var cached = JsonSerializer.Deserialize<T>(raw.ToString(), JsonOptions);
                    if (cached != null)
                    {
                        value = cached;
                        return true;
                    }
                }
                return false;
            }
            catch
            {
                // Redis 不可用时降级为本地缓存，避免影响鉴权主流程
            }
        }
        return TryGetLocal(key, out value);
    }

    public void Set<T>(string key, T value)
    {
        if (!Enabled || string.IsNullOrEmpty(key) || value == null) return;
        if (_redis != null)
        {
            try
            {
                _redis.StringSet(ResolveRedisKey(key), JsonSerializer.Serialize(value, JsonOptions), _ttl);
                return;
            }
            catch
            {
                // Redis 不可用时降级为本地缓存
            }
        }
        _entries[key] = new Entry { Value = value, ExpiresAt = DateTimeOffset.UtcNow.Add(_ttl) };
    }

    public void Remove(string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        _entries.TryRemove(key, out _);
        if (_redis != null)
        {
            try { _redis.KeyDelete(ResolveRedisKey(key)); }
            catch { /* 忽略 Redis 删除失败，键会按 TTL 过期 */ }
        }
    }

    public void Clear()
    {
        _entries.Clear();
        if (_redis != null)
        {
            try { _redis.StringIncrement(VersionKey); }
            catch { /* 忽略 Redis 失效失败，缓存将在 TTL 后过期 */ }
        }
    }

    private bool TryGetLocal<T>(string key, out T value)
    {
        value = default;
        if (!_entries.TryGetValue(key, out var entry)) return false;
        if (entry.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            _entries.TryRemove(key, out _);
            return false;
        }
        if (entry.Value is T typed)
        {
            value = typed;
            return true;
        }
        return false;
    }
}
