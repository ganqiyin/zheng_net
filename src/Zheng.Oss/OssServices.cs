using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Zheng.Common;

namespace Zheng.Oss;

public static class OssResultConstant
{
    public static readonly (int Code, string Message) FAILED = (0, "failed");
    public static readonly (int Code, string Message) SUCCESS = (1, "success");
}

public class OssResult : BaseResult
{
    public OssResult((int Code, string Message) constant, object data) : base(constant.Code, constant.Message, data) { }
}

public class AliyunOssOptions
{
    public string Endpoint { get; set; } = "oss-cn-hangzhou.aliyuncs.com";
    public string AccessKeyId { get; set; } = "";
    public string AccessKeySecret { get; set; } = "";
    public string BucketName { get; set; } = "zheng";
    public int PolicyExpireSeconds { get; set; } = 1800;
    public int MaxSizeMb { get; set; } = 100;
    public string CallbackUrl { get; set; } = "";
    public bool UseHttps { get; set; }
}

/// <summary>对应 com.zheng.oss.web.service.AliyunOssService（OSS 直传 policy 生成）</summary>
public class AliyunOssService
{
    private static readonly HttpClient SharedHttpClient = new();

    public AliyunOssOptions Options { get; }

    public AliyunOssService(IConfiguration configuration)
    {
        Options = new AliyunOssOptions();
        configuration.GetSection("AliyunOss").Bind(Options);
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Options.AccessKeyId) &&
                                !string.IsNullOrWhiteSpace(Options.AccessKeySecret) &&
                                !string.IsNullOrWhiteSpace(Options.BucketName);

    private string Host => (Options.Endpoint ?? "")
        .Replace("https://", "", StringComparison.OrdinalIgnoreCase)
        .Replace("http://", "", StringComparison.OrdinalIgnoreCase)
        .TrimEnd('/');

    private string Bucket => (Options.BucketName ?? "").Trim('/');

    private string Scheme => Options.UseHttps ||
                             (Options.Endpoint?.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ?? false)
        ? "https"
        : "http";

    private string BaseUrl => $"{Scheme}://{Bucket}.{Host}";

    public Dictionary<string, object> Policy()
    {
        var result = new Dictionary<string, object>();
        var dir = DateTime.Now.ToString("yyyyMMdd");
        var expiration = DateTimeOffset.UtcNow.AddSeconds(Options.PolicyExpireSeconds).ToString("yyyy-MM-ddTHH:mm:ssZ");
        var maxSize = (long)Options.MaxSizeMb * 1024 * 1024;

        var policyDoc = new Dictionary<string, object>
        {
            ["expiration"] = expiration,
            ["conditions"] = new object[]
            {
                new object[] { "content-length-range", 0, maxSize },
                new object[] { "starts-with", "$key", dir }
            }
        };
        var policyJson = JsonSerializer.Serialize(policyDoc);
        var policy = Convert.ToBase64String(Encoding.UTF8.GetBytes(policyJson));

        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(Options.AccessKeySecret ?? ""));
        var signature = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(policy)));

        var callback = new Dictionary<string, object>
        {
            ["callbackUrl"] = Options.CallbackUrl,
            ["callbackBody"] = "filename=${object}&size=${size}&mimeType=${mimeType}&height=${imageInfo.height}&width=${imageInfo.width}",
            ["callbackBodyType"] = "application/x-www-form-urlencoded"
        };
        var callbackData = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(callback)));

        result["OSSAccessKeyId"] = Options.AccessKeyId;
        result["policy"] = policy;
        result["signature"] = signature;
        result["dir"] = dir;
        result["callback"] = callbackData;
        result["action"] = BaseUrl;
        return result;
    }

    public string PublicObjectUrl(string objectKey)
        => $"{BaseUrl}/{objectKey}";

    /// <summary>
    /// 生成 OSS REST API 签名（Signature V1）：
    /// VERB \n Content-MD5 \n Content-Type \n Date \n CanonicalizedResource。
    /// </summary>
    public string BuildSignature(string verb, string contentMd5, string contentType, string date,
        string canonicalizedResource, string canonicalizedOssHeaders = "")
    {
        var stringToSign = $"{verb}\n{contentMd5}\n{contentType}\n{date}\n{canonicalizedOssHeaders}{canonicalizedResource}";
        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(Options.AccessKeySecret ?? ""));
        return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(stringToSign)));
    }

    private string BuildObjectRequestUrl(string objectKey)
    {
        var encodedKey = string.Join("/", objectKey.Split('/').Select(Uri.EscapeDataString));
        return $"{BaseUrl}/{encodedKey}";
    }

    private static void ValidateObjectKey(string objectKey)
    {
        if (string.IsNullOrWhiteSpace(objectKey)) throw new ArgumentException("objectKey required", nameof(objectKey));
        if (objectKey.StartsWith("/", StringComparison.Ordinal) || objectKey.Contains("..", StringComparison.Ordinal) ||
            objectKey.Contains('\\'))
            throw new ArgumentException("invalid objectKey", nameof(objectKey));
    }

    private AuthorizationHeaderValue EnsureAuthorization(string verb, string objectKey, string contentType,
        string date, string contentMd5 = "")
    {
        if (!IsConfigured) throw new InvalidOperationException("aliyun oss not configured");
        var resource = $"/{Bucket}/{objectKey}";
        var signature = BuildSignature(verb, contentMd5 ?? "", contentType ?? "", date, resource);
        return new AuthorizationHeaderValue($"OSS {Options.AccessKeyId}:{signature}");
    }

    private readonly struct AuthorizationHeaderValue
    {
        public string Value { get; }
        public AuthorizationHeaderValue(string value) => Value = value;
    }

    /// <summary>通过 OSS REST API（PUT Object）上传文件流，返回公网访问 URL。</summary>
    public async Task<string> PutObjectAsync(string objectKey, Stream content, string contentType,
        CancellationToken cancellationToken = default)
    {
        ValidateObjectKey(objectKey);
        if (content == null) throw new ArgumentNullException(nameof(content));
        var mimeType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType;
        var date = DateTime.UtcNow.ToString("R", CultureInfo.InvariantCulture);
        var auth = EnsureAuthorization("PUT", objectKey, mimeType, date);

        using var request = new HttpRequestMessage(HttpMethod.Put, BuildObjectRequestUrl(objectKey));
        request.Headers.TryAddWithoutValidation("Date", date);
        request.Headers.TryAddWithoutValidation("Authorization", auth.Value);
        var streamContent = new StreamContent(content);
        streamContent.Headers.ContentType = MediaTypeHeaderValue.Parse(mimeType);
        request.Content = streamContent;

        using var response = await SharedHttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"OSS upload failed: HTTP {(int)response.StatusCode} {body}");
        }
        return PublicObjectUrl(objectKey);
    }

    /// <summary>通过 OSS REST API（GET Object）下载文件，返回内容流、MIME 与长度。</summary>
    public async Task<(Stream Stream, string ContentType, long Length)> GetObjectAsync(string objectKey,
        CancellationToken cancellationToken = default)
    {
        ValidateObjectKey(objectKey);
        var date = DateTime.UtcNow.ToString("R", CultureInfo.InvariantCulture);
        var auth = EnsureAuthorization("GET", objectKey, "", date);

        using var request = new HttpRequestMessage(HttpMethod.Get, BuildObjectRequestUrl(objectKey));
        request.Headers.TryAddWithoutValidation("Date", date);
        request.Headers.TryAddWithoutValidation("Authorization", auth.Value);

        using var response = await SharedHttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"OSS download failed: HTTP {(int)response.StatusCode} {body}");
        }
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        var mimeType = response.Content.Headers.ContentType?.ToString() ?? "application/octet-stream";
        return (new MemoryStream(bytes), mimeType, bytes.Length);
    }
}

/// <summary>对应 com.zheng.oss.web.controller.AliyunOssController</summary>
public class AliyunOssController : ControllerBase
{
    private readonly AliyunOssService _aliyunOssService;
    private readonly AliyunOssOptions _options;

    public AliyunOssController(AliyunOssService aliyunOssService)
    {
        _aliyunOssService = aliyunOssService;
        _options = aliyunOssService.Options;
    }

    [HttpGet("/aliyun/oss/policy")]
    public IActionResult Policy(string callback)
    {
        var result = _aliyunOssService.Policy();
        if (string.IsNullOrWhiteSpace(callback)) return Ok(result);
        var json = JsonSerializer.Serialize(result);
        return Content($"{callback}({json})", "application/javascript; charset=utf-8");
    }

    [HttpPost("/aliyun/oss/callback")]
    public async Task<object> Callback()
    {
        string filename = null, size = null, mimeType = null, width = null, height = null;
        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync();
            filename = form["filename"];
            size = form["size"];
            mimeType = form["mimeType"];
            width = form["width"];
            height = form["height"];
        }
        var data = new Dictionary<string, object>
        {
            ["filename"] = _aliyunOssService.PublicObjectUrl(filename),
            ["size"] = size,
            ["mimeType"] = mimeType,
            ["width"] = width,
            ["height"] = height
        };
        return new OssResult(OssResultConstant.SUCCESS, data);
    }

    /// <summary>通过服务端中转上传文件流到 OSS（multipart/form-data：file，可选 dir / objectKey）。</summary>
    [HttpPost("/aliyun/oss/upload")]
    public async Task<object> Upload(IFormFile file, string dir, string objectKey)
    {
        if (!_aliyunOssService.IsConfigured)
            return new OssResult(OssResultConstant.FAILED, "aliyun oss not configured");
        if (file == null || file.Length == 0)
            return new OssResult(OssResultConstant.FAILED, "file required");

        string key;
        if (!string.IsNullOrWhiteSpace(objectKey))
        {
            key = objectKey.TrimStart('/');
        }
        else
        {
            var folder = string.IsNullOrWhiteSpace(dir) ? DateTime.Now.ToString("yyyyMMdd") : dir.Trim('/');
            var fileName = Path.GetFileName(file.FileName);
            if (string.IsNullOrWhiteSpace(fileName)) fileName = Guid.NewGuid().ToString("N");
            key = $"{folder}/{fileName}";
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var url = await _aliyunOssService.PutObjectAsync(key, stream, file.ContentType);
            return new OssResult(OssResultConstant.SUCCESS, new Dictionary<string, object>
            {
                ["url"] = url,
                ["key"] = key,
                ["size"] = file.Length,
                ["mimeType"] = file.ContentType
            });
        }
        catch (Exception ex)
        {
            return new OssResult(OssResultConstant.FAILED, ex.Message);
        }
    }

    /// <summary>通过服务端中转下载 OSS 对象（query：key）。</summary>
    [HttpGet("/aliyun/oss/download")]
    public async Task<IActionResult> Download(string key)
    {
        if (!_aliyunOssService.IsConfigured)
            return Ok(new OssResult(OssResultConstant.FAILED, "aliyun oss not configured"));
        if (string.IsNullOrWhiteSpace(key))
            return Ok(new OssResult(OssResultConstant.FAILED, "key required"));
        try
        {
            var (stream, contentType, _) = await _aliyunOssService.GetObjectAsync(key);
            var fileName = Path.GetFileName(key);
            return File(stream, contentType, string.IsNullOrWhiteSpace(fileName) ? "download" : fileName);
        }
        catch (Exception ex)
        {
            return Ok(new OssResult(OssResultConstant.FAILED, ex.Message));
        }
    }
}

/// <summary>对应 com.zheng.oss.web.controller.DemoController（OSS 演示接口）</summary>
public class OssDemoController : ControllerBase
{
    private readonly AliyunOssService _aliyunOssService;
    private readonly AliyunOssOptions _options;

    public OssDemoController(AliyunOssService aliyunOssService)
    {
        _aliyunOssService = aliyunOssService;
        _options = aliyunOssService.Options;
    }

    private bool IsConfigured => !string.IsNullOrWhiteSpace(_options.AccessKeyId) &&
                                 !string.IsNullOrWhiteSpace(_options.AccessKeySecret);

    [HttpGet("/demo/aliyun/upload1")]
    public string Upload1() => IsConfigured
        ? "success"
        : "failed: aliyun oss not configured (see appsettings AliyunOss)";

    [HttpGet("/demo/aliyun/upload2")]
    public string Upload2() => IsConfigured
        ? "success"
        : "failed: aliyun oss not configured (see appsettings AliyunOss)";

    [HttpGet("/demo/aliyun/download1")]
    public string Download1() => IsConfigured
        ? ""
        : "failed: aliyun oss not configured (see appsettings AliyunOss)";

    [HttpGet("/demo/aliyun/download2")]
    public string Download2() => _aliyunOssService.PublicObjectUrl("file.png");

    [HttpGet("/demo/aliyun/upload")]
    [ApiOperation("OSS 直传演示")]
    public object Upload() => new { policy = _aliyunOssService.Policy() };
}
