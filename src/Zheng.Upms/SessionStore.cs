using System.Collections.Concurrent;

namespace Zheng.Upms;

/// <summary>
/// 在线会话信息（对应 UpmsSession + Shiro Session，Serilog/Jackson 序列化字段保持风格一致）
/// </summary>
public class UpmsSessionInfo
{
    public string Id { get; set; }
    public string Username { get; set; }
    public string UserAgent { get; set; }
    public string Host { get; set; }
    /// <summary>on_line / off_line / force_logout</summary>
    public string Status { get; set; } = "off_line";
    public long StartTimestamp { get; set; }
    public long LastAccessTime { get; set; }
    public long Timeout { get; set; }
    public Dictionary<string, object> Attributes { get; set; } = new();
}

/// <summary>
/// 分布式会话/SSO code 存储的 .NET 抽象。
/// 默认内存实现（UpmsSessionStore），可通过配置切换为 Redis 实现（RedisUpmsSessionStore）。
/// </summary>
public interface IUpmsSessionStore
{
    UpmsSessionInfo Create(string id, string username, string userAgent, string host, long timeoutMs);
    UpmsSessionInfo Get(string id);
    bool Touch(string id, long timeoutMs);
    void UpdateStatus(string id, string status);
    void MarkForceLogout(string id);
    bool IsForceLogout(string id);
    string IssueCode(string sessionId, int ttlSeconds);
    string GetCodeBySession(string sessionId);
    bool ValidateCode(string code);
    void Remove(string sessionId);
    void RemoveCode(string code);
    (long total, List<UpmsSessionInfo> rows) GetActiveSessions(int offset, int limit);
    int Forceout(string ids);
}

/// <summary>
/// 会话/SSO code 存储的线程安全内存实现（默认，零外部依赖）。
/// </summary>
public class UpmsSessionStore : IUpmsSessionStore
{
    private readonly ConcurrentDictionary<string, UpmsSessionInfo> _sessions = new();
    private readonly ConcurrentDictionary<string, string> _sessionCodes = new(); // sessionId -> code
    private readonly ConcurrentDictionary<string, string> _codes = new();        // code -> code
    private readonly ConcurrentDictionary<string, DateTime> _sessionExpiry = new();
    private readonly ConcurrentDictionary<string, DateTime> _codeExpiry = new();
    private readonly List<string> _sessionOrder = new();
    private readonly object _orderLock = new();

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
        _sessions[id] = session;
        _sessionExpiry[id] = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        lock (_orderLock)
        {
            if (!_sessionOrder.Contains(id)) _sessionOrder.Add(id);
        }
        return session;
    }

    public UpmsSessionInfo Get(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (!_sessions.TryGetValue(id, out var session)) return null;
        if (_sessionExpiry.TryGetValue(id, out var expiry) && expiry < DateTime.UtcNow)
        {
            Remove(id);
            return null;
        }
        return session;
    }

    public bool Touch(string id, long timeoutMs)
    {
        var session = Get(id);
        if (session == null) return false;
        session.LastAccessTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _sessionExpiry[id] = DateTime.UtcNow.AddMilliseconds(timeoutMs > 0 ? timeoutMs : session.Timeout);
        return true;
    }

    public void UpdateStatus(string id, string status)
    {
        var session = Get(id);
        if (session != null) session.Status = status;
    }

    public void MarkForceLogout(string id)
    {
        var session = Get(id);
        if (session == null) return;
        session.Status = "force_logout";
        session.Attributes["FORCE_LOGOUT"] = "FORCE_LOGOUT";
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
        _sessionCodes[sessionId] = code;
        _codes[code] = code;
        var expiry = DateTime.UtcNow.AddSeconds(ttlSeconds);
        _codeExpiry[code] = expiry;
        _codeExpiry[SessionCodeKey(sessionId)] = expiry;
        return code;
    }

    private static string SessionCodeKey(string sessionId) => "sid:" + sessionId;

    public string GetCodeBySession(string sessionId)
    {
        if (string.IsNullOrEmpty(sessionId)) return null;
        if (_sessionCodes.TryGetValue(sessionId, out var code) &&
            _codeExpiry.TryGetValue(SessionCodeKey(sessionId), out var exp) && exp >= DateTime.UtcNow)
        {
            return code;
        }
        return null;
    }

    public bool ValidateCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        return _codes.ContainsKey(code) &&
               _codeExpiry.TryGetValue(code, out var exp) && exp >= DateTime.UtcNow;
    }

    public void Remove(string sessionId)
    {
        if (string.IsNullOrEmpty(sessionId)) return;
        _sessions.TryRemove(sessionId, out _);
        _sessionExpiry.TryRemove(sessionId, out _);
        if (_sessionCodes.TryRemove(sessionId, out var code))
        {
            _codes.TryRemove(code, out _);
            _codeExpiry.TryRemove(code, out _);
        }
        _codeExpiry.TryRemove(SessionCodeKey(sessionId), out _);
        lock (_orderLock)
        {
            _sessionOrder.Remove(sessionId);
        }
    }

    public void RemoveCode(string code)
    {
        if (string.IsNullOrEmpty(code)) return;
        _codes.TryRemove(code, out _);
        _codeExpiry.TryRemove(code, out _);
    }

    public (long total, List<UpmsSessionInfo> rows) GetActiveSessions(int offset, int limit)
    {
        if (offset < 0) offset = 0;
        if (limit <= 0) limit = 10;
        var ids = new List<string>();
        lock (_orderLock)
        {
            // 过滤已过期会话
            for (var i = _sessionOrder.Count - 1; i >= 0; i--)
            {
                if (Get(_sessionOrder[i]) == null) _sessionOrder.RemoveAt(i);
            }
            ids = _sessionOrder.ToList();
        }
        var total = (long)ids.Count;
        var rows = ids.Skip(offset).Take(limit).Select(Get).Where(s => s != null).ToList();
        return (total, rows);
    }

    public int Forceout(string ids)
    {
        if (string.IsNullOrWhiteSpace(ids)) return 0;
        var parts = ids.Split(',', StringSplitOptions.RemoveEmptyEntries);
        foreach (var id in parts) MarkForceLogout(id.Trim());
        return parts.Length;
    }
}
