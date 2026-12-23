using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace Zheng.Common;

/// <summary>MD5 工具（对应 com.zheng.common.util.MD5Util，输出大写十六进制）</summary>
public static class MD5Util
{
    private const string HexChars = "0123456789ABCDEF";

    public static string md5(string content)
    {
        if (content == null) content = "";
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(content));
        var chars = new char[hash.Length * 2];
        for (var i = 0; i < hash.Length; i++)
        {
            chars[i * 2] = HexChars[(hash[i] >> 4) & 0xF];
            chars[i * 2 + 1] = HexChars[hash[i] & 0xF];
        }
        return new string(chars);
    }
}

/// <summary>字符串工具（对应 com.zheng.common.util.StringUtil 的核心方法）</summary>
public static class StringUtil
{
    private static readonly Regex LinePattern = new("_(\\w)", RegexOptions.Compiled);
    private static readonly Regex HumpPattern = new("([A-Z])", RegexOptions.Compiled);

    public static bool IsBlank(string s) => string.IsNullOrWhiteSpace(s);
    public static bool IsNotBlank(string s) => !string.IsNullOrWhiteSpace(s);

    public static string LineToHump(string str)
    {
        if (string.IsNullOrEmpty(str)) return str;
        var s = LinePattern.Replace(str.ToLowerInvariant(), m => m.Groups[1].Value.ToUpperInvariant());
        return char.ToUpperInvariant(s[0]) + s[1..];
    }

    public static string HumpToLine(string str)
    {
        if (string.IsNullOrEmpty(str)) return str;
        return HumpPattern.Replace(str, m => "_" + m.Value.ToLowerInvariant());
    }

    public static string ToLowerCaseFirstOne(string s)
    {
        if (IsBlank(s)) return s;
        if (char.IsLower(s[0])) return s;
        return char.ToLowerInvariant(s[0]) + s[1..];
    }
}

/// <summary>请求工具（对应 com.zheng.common.util.RequestUtil）</summary>
public static class RequestUtil
{
    public static string GetIpAddr(HttpContext context)
    {
        if (context == null) return "";
        var headers = context.Request.Headers;
        var ip = headers["X-Forwarded-For"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(ip) || string.Equals(ip, "unknown", StringComparison.OrdinalIgnoreCase))
            ip = headers["X-Real-IP"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(ip) || string.Equals(ip, "unknown", StringComparison.OrdinalIgnoreCase))
            ip = context.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(ip)) return "";
        var comma = ip.IndexOf(',');
        return comma > 0 ? ip[..comma].Trim() : ip.Trim();
    }

    public static string GetBasePath(HttpRequest request)
    {
        if (request == null) return "";
        return $"{request.Scheme}://{request.Host}{request.PathBase}";
    }
}

/// <summary>雪花算法（对应 com.zheng.common.util.key.SnowflakeIdWorker）</summary>
public class SnowflakeIdWorker
{
    private const long Twepoch = 1420041600000L;
    private const long WorkerIdBits = 5L;
    private const long DatacenterIdBits = 5L;
    private const long MaxWorkerId = -1L ^ (-1L << (int)WorkerIdBits);
    private const long MaxDatacenterId = -1L ^ (-1L << (int)DatacenterIdBits);
    private const long SequenceBits = 12L;
    private const long WorkerIdShift = SequenceBits;
    private const long DatacenterIdShift = SequenceBits + WorkerIdBits;
    private const long TimestampLeftShift = SequenceBits + WorkerIdBits + DatacenterIdBits;
    private const long SequenceMask = -1L ^ (-1L << (int)SequenceBits);

    private readonly long _workerId;
    private readonly long _datacenterId;
    private long _sequence;
    private long _lastTimestamp = -1L;
    private readonly object _lock = new();

    public SnowflakeIdWorker(long workerId, long datacenterId)
    {
        if (workerId > MaxWorkerId || workerId < 0)
            throw new ArgumentException($"worker Id can't be greater than {MaxWorkerId} or less than 0");
        if (datacenterId > MaxDatacenterId || datacenterId < 0)
            throw new ArgumentException($"datacenter Id can't be greater than {MaxDatacenterId} or less than 0");
        _workerId = workerId;
        _datacenterId = datacenterId;
    }

    public long NextId()
    {
        lock (_lock)
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (timestamp < _lastTimestamp)
                throw new InvalidOperationException(
                    $"Clock moved backwards. Refusing to generate id for {_lastTimestamp - timestamp} milliseconds");
            if (_lastTimestamp == timestamp)
            {
                _sequence = (_sequence + 1) & SequenceMask;
                if (_sequence == 0) timestamp = WaitNextMillis(_lastTimestamp);
            }
            else
            {
                _sequence = 0L;
            }
            _lastTimestamp = timestamp;
            return ((timestamp - Twepoch) << (int)TimestampLeftShift)
                   | (_datacenterId << (int)DatacenterIdShift)
                   | (_workerId << (int)WorkerIdShift)
                   | _sequence;
        }
    }

    private static long WaitNextMillis(long lastTimestamp)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        while (timestamp <= lastTimestamp) timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return timestamp;
    }
}
