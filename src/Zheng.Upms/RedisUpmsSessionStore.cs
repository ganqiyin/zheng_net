using System.Text.Json;
using StackExchange.Redis;

namespace Zheng.Upms;

/// <summary>
/// 基于 Redis 的会话/SSO code 存储，对应原项目 UpmsSessionDao（Shiro Session + Redis）。
/// 配置：Zheng:Upms:SessionStore=Redis，ConnectionStrings:Redis=127.0.0.1:6379。
/// </summary>
public class RedisUpmsSessionStore : IUpmsSessionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IDatabase _db;
    private readonly string _prefix;

    public RedisUpmsSessionStore(IConnectionMultiplexer connection, string keyPrefix = "zheng:upms:")
    {
        _db = connection.GetDatabase();
        _prefix = keyPrefix;
    }

    private string SessionKey(string id) => _prefix + "session:" + id;
    private string SessionIndexKey => _prefix + "sessions";
    private string SessionCodeKey(string sessionId) => _prefix + "session:code:" + sessionId;
    private string CodeKey(string code) => _prefix + "code:" + code;

    public UpmsSessionInfo Create(string id, string username, string userAgent, string host, long timeoutMs)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var session = new UpmsSessionInfo
        {
            Id = id,
            Username = username,
            UserAgent = userAgent,
            Host = host,
            Status = "on_line",
            StartTimestamp = now,
            LastAccessTime = now,
            Timeout = timeoutMs
        };
        WriteSession(session, timeoutMs);
        _db.SortedSetAdd(SessionIndexKey, id, now);
        return session;
    }

    public UpmsSessionInfo Get(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        var value = _db.StringGet(SessionKey(id));
        if (value.IsNullOrEmpty) return null;
        try
        {
            return JsonSerializer.Deserialize<UpmsSessionInfo>(value.ToString(), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public bool Touch(string id, long timeoutMs)
    {
        var session = Get(id);
        if (session == null) return false;
        session.LastAccessTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var ttl = timeoutMs > 0 ? timeoutMs : (session.Timeout > 0 ? session.Timeout : 1800000);
        WriteSession(session, ttl);
        return true;
    }

    public void UpdateStatus(string id, string status)
    {
        var session = Get(id);
        if (session == null) return;
        session.Status = status;
        WriteSession(session, session.Timeout > 0 ? session.Timeout : 1800000);
    }

    public void MarkForceLogout(string id)
    {
        var session = Get(id);
        if (session == null) return;
        session.Status = "force_logout";
        session.Attributes["FORCE_LOGOUT"] = "FORCE_LOGOUT";
        WriteSession(session, session.Timeout > 0 ? session.Timeout : 1800000);
    }

    public bool IsForceLogout(string id)
    {
        var session = Get(id);
        return session == null || session.Status == "force_logout";
    }

    public string IssueCode(string sessionId, int ttlSeconds)
    {
        if (ttlSeconds <= 0) ttlSeconds = 1800;
        var code = Guid.NewGuid().ToString();
        var ttl = TimeSpan.FromSeconds(ttlSeconds);
        _db.StringSet(SessionCodeKey(sessionId), code, ttl);
        _db.StringSet(CodeKey(code), code, ttl);
        return code;
    }

    public string GetCodeBySession(string sessionId)
    {
        if (string.IsNullOrEmpty(sessionId)) return null;
        var value = _db.StringGet(SessionCodeKey(sessionId));
        return value.IsNullOrEmpty ? null : value.ToString();
    }

    public bool ValidateCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        return _db.KeyExists(CodeKey(code));
    }

    public void Remove(string sessionId)
    {
        if (string.IsNullOrEmpty(sessionId)) return;
        var code = GetCodeBySession(sessionId);
        _db.KeyDelete(SessionKey(sessionId));
        _db.SortedSetRemove(SessionIndexKey, sessionId);
        _db.KeyDelete(SessionCodeKey(sessionId));
        if (!string.IsNullOrEmpty(code)) _db.KeyDelete(CodeKey(code));
    }

    public void RemoveCode(string code)
    {
        if (!string.IsNullOrEmpty(code)) _db.KeyDelete(CodeKey(code));
    }

    public (long total, List<UpmsSessionInfo> rows) GetActiveSessions(int offset, int limit)
    {
        if (offset < 0) offset = 0;
        if (limit <= 0) limit = 10;
        var ids = _db.SortedSetRangeByRank(SessionIndexKey, 0, -1);
        var active = new List<UpmsSessionInfo>();
        foreach (var redisValue in ids)
        {
            var id = redisValue.ToString();
            var session = Get(id);
            if (session == null)
            {
                _db.SortedSetRemove(SessionIndexKey, id);
                continue;
            }
            active.Add(session);
        }
        return (active.Count, active.Skip(offset).Take(limit).ToList());
    }

    public int Forceout(string ids)
    {
        if (string.IsNullOrWhiteSpace(ids)) return 0;
        var parts = ids.Split(',', StringSplitOptions.RemoveEmptyEntries);
        foreach (var id in parts) MarkForceLogout(id.Trim());
        return parts.Length;
    }

    private void WriteSession(UpmsSessionInfo session, long timeoutMs)
    {
        var ttl = timeoutMs > 0 ? timeoutMs : 1800000;
        _db.StringSet(SessionKey(session.Id),
            JsonSerializer.Serialize(session, JsonOptions),
            TimeSpan.FromMilliseconds(ttl));
    }
}
