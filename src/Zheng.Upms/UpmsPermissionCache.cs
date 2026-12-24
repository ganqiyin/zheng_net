using System.Collections.Concurrent;

namespace Zheng.Upms;

/// <summary>
/// 用户权限/角色查询缓存（对应原项目 UpmsApiService 的 ...ByCache 方法）。
/// TTL 由 Zheng:Upms:PermissionCacheSeconds 配置，默认 60 秒，0 表示关闭缓存。
/// RBAC 写操作（用户角色、角色权限、用户权限、用户/角色/权限增删改）会主动清空缓存。
/// </summary>
public class UpmsPermissionCache
{
    private sealed class Entry
    {
        public object Value { get; init; }
        public DateTimeOffset ExpiresAt { get; init; }
    }

    private readonly ConcurrentDictionary<string, Entry> _entries = new();
    private readonly TimeSpan _ttl;

    public UpmsPermissionCache(int ttlSeconds = 60)
    {
        _ttl = TimeSpan.FromSeconds(Math.Max(0, ttlSeconds));
    }

    public bool Enabled => _ttl > TimeSpan.Zero;

    public int Count => _entries.Count;

    public bool TryGet<T>(string key, out T value)
    {
        value = default;
        if (!Enabled || string.IsNullOrEmpty(key)) return false;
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

    public void Set<T>(string key, T value)
    {
        if (!Enabled || string.IsNullOrEmpty(key) || value == null) return;
        _entries[key] = new Entry { Value = value, ExpiresAt = DateTimeOffset.UtcNow.Add(_ttl) };
    }

    public void Remove(string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        _entries.TryRemove(key, out _);
    }

    public void Clear() => _entries.Clear();
}
