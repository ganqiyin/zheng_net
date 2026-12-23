using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
}

/// <summary>对应 com.zheng.oss.web.service.AliyunOssService（OSS 直传 policy 生成）</summary>
public class AliyunOssService
{
    public AliyunOssOptions Options { get; }

    public AliyunOssService(IConfiguration configuration)
    {
        Options = new AliyunOssOptions();
        configuration.GetSection("AliyunOss").Bind(Options);
    }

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
        result["action"] = $"http://{Options.BucketName}.{Options.Endpoint}";
        return result;
    }

    public string PublicObjectUrl(string objectKey)
        => $"http://{Options.BucketName}.{Options.Endpoint}/{objectKey}";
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
