using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Zheng.Oss;
using Zheng.Pay;
using Xunit;

namespace Zheng.Tests;

public class PayOssTests
{
    private static IConfiguration Config(Dictionary<string, string> values)
        => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void Alipay_BuildPagePayParameters_SignsAndVerifies()
    {
        using var rsa = RSA.Create(2048);
        var config = Config(new Dictionary<string, string>
        {
            ["Alipay:AppId"] = "2021000000000000",
            ["Alipay:RsaPrivateKey"] = rsa.ExportPkcs8PrivateKeyPem(),
            ["Alipay:AlipayPublicKey"] = rsa.ExportSubjectPublicKeyInfoPem(),
            ["Alipay:ReturnUrl"] = "http://127.0.0.1:5005/alipay/returnUrl",
            ["Alipay:NotifyUrl"] = "http://127.0.0.1:5005/alipay/notifyUrl"
        });
        var service = new AlipayService(config);
        Assert.True(service.IsConfigured);
        Assert.True(service.CanVerify);

        var parameters = service.BuildPagePayParameters("alipay.trade.page.pay", "FAST_INSTANT_TRADE_PAY",
            "order-1", "12.34", "测试订单");
        Assert.Equal("alipay.trade.page.pay", parameters["method"]);
        Assert.Equal("http://127.0.0.1:5005/alipay/returnUrl", parameters["return_url"]);
        Assert.Contains("order-1", parameters["biz_content"]);
        Assert.False(string.IsNullOrEmpty(parameters["sign"]));

        // 请求签名内容剔除 sign，保留 sign_type
        var signContent = AlipayService.GetSignContent(parameters, excludeSignType: false);
        Assert.True(AlipayService.VerifyData(signContent, parameters["sign"], rsa.ExportSubjectPublicKeyInfoPem(), "RSA2"));
        Assert.False(AlipayService.VerifyData(signContent + "&tamper=1", parameters["sign"], rsa.ExportSubjectPublicKeyInfoPem(), "RSA2"));
    }

    [Fact]
    public void Alipay_Verify_Notify_ValidatesAndRejectsTampered()
    {
        using var rsa = RSA.Create(2048);
        var config = Config(new Dictionary<string, string>
        {
            ["Alipay:AppId"] = "2021000000000000",
            ["Alipay:AlipayPublicKey"] = rsa.ExportSubjectPublicKeyInfoPem()
        });
        var service = new AlipayService(config);

        var values = new Dictionary<string, string>
        {
            ["out_trade_no"] = "order-1",
            ["trade_no"] = "2026122422001",
            ["total_amount"] = "0.01",
            ["trade_status"] = "TRADE_SUCCESS",
            ["sign_type"] = "RSA2"
        };
        var content = AlipayService.GetSignContent(values, excludeSignType: true);
        values["sign"] = AlipayService.SignData(content, rsa.ExportPkcs8PrivateKeyPem(), "RSA2");
        Assert.True(service.Verify(values));

        values["total_amount"] = "999.00";
        Assert.False(service.Verify(values));
    }

    [Fact]
    public async Task Alipay_NotConfigured_ReturnsFailed()
    {
        var service = new AlipayService(Config(new Dictionary<string, string>()));
        Assert.False(service.IsConfigured);
        Assert.False(service.CanVerify);
        var result = await service.ExecuteAsync("alipay.trade.query", new { out_trade_no = "x" });
        Assert.Equal(PayResultConstant.FAILED.Code, result.Code);
        Assert.Equal("alipay not configured", result.Data);
    }

    [Fact]
    public void Alipay_GetSignContent_SortsAndSkipsEmpty()
    {
        var content = AlipayService.GetSignContent(new Dictionary<string, string>
        {
            ["b"] = "2",
            ["a"] = "1",
            ["empty"] = "",
            ["sign"] = "ignored",
            ["sign_type"] = "RSA2"
        }, excludeSignType: true);
        Assert.Equal("a=1&b=2", content);

        var withSignType = AlipayService.GetSignContent(new Dictionary<string, string>
        {
            ["b"] = "2",
            ["a"] = "1",
            ["sign"] = "ignored",
            ["sign_type"] = "RSA2"
        }, excludeSignType: false);
        Assert.Equal("a=1&b=2&sign_type=RSA2", withSignType);
    }

    [Fact]
    public void Oss_Policy_GeneratesSignedPolicy()
    {
        var service = new AliyunOssService(Config(new Dictionary<string, string>
        {
            ["AliyunOss:AccessKeyId"] = "ak",
            ["AliyunOss:AccessKeySecret"] = "sk",
            ["AliyunOss:BucketName"] = "bucket",
            ["AliyunOss:Endpoint"] = "oss-cn-hangzhou.aliyuncs.com",
            ["AliyunOss:PolicyExpireSeconds"] = "600",
            ["AliyunOss:MaxSizeMb"] = "10",
            ["AliyunOss:CallbackUrl"] = "http://127.0.0.1:5005/aliyun/oss/callback"
        }));
        Assert.True(service.IsConfigured);
        var policy = service.Policy();
        Assert.Equal("ak", policy["OSSAccessKeyId"]);
        Assert.Equal("http://bucket.oss-cn-hangzhou.aliyuncs.com", policy["action"]);
        Assert.Equal(DateTime.Now.ToString("yyyyMMdd"), policy["dir"]);

        // policy 为 Base64 JSON，包含最大与大小限制条件
        var policyJson = Encoding.UTF8.GetString(Convert.FromBase64String((string)policy["policy"]));
        Assert.Contains("content-length-range", policyJson);
        Assert.Contains("10485760", policyJson);

        // 直传签名为 HMACSHA1(secret, policyBase64)
        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes("sk"));
        var expected = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes((string)policy["policy"])));
        Assert.Equal(expected, policy["signature"]);
        Assert.Equal("http://bucket.oss-cn-hangzhou.aliyuncs.com/file.png", service.PublicObjectUrl("file.png"));
    }

    [Fact]
    public void Oss_BuildSignature_UsesRestStringToSign()
    {
        var service = new AliyunOssService(Config(new Dictionary<string, string>
        {
            ["AliyunOss:AccessKeyId"] = "ak",
            ["AliyunOss:AccessKeySecret"] = "secret",
            ["AliyunOss:BucketName"] = "bucket",
            ["AliyunOss:Endpoint"] = "oss-cn-hangzhou.aliyuncs.com"
        }));
        const string date = "Thu, 17 Nov 2005 18:49:58 GMT";
        var signature = service.BuildSignature("PUT", "", "text/plain", date, "/bucket/dir/a.txt");

        var stringToSign = $"PUT\n\ntext/plain\n{date}\n/bucket/dir/a.txt";
        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes("secret"));
        var expected = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(stringToSign)));
        Assert.Equal(expected, signature);
    }

    [Fact]
    public async Task Oss_PutAndGet_UnconfiguredOrInvalidKey_Throws()
    {
        var service = new AliyunOssService(Config(new Dictionary<string, string>
        {
            ["AliyunOss:BucketName"] = "bucket",
            ["AliyunOss:Endpoint"] = "oss-cn-hangzhou.aliyuncs.com"
        }));
        Assert.False(service.IsConfigured);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.PutObjectAsync("a.txt", new MemoryStream(new byte[] { 1 }), "text/plain"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.GetObjectAsync("../secret"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.GetObjectAsync(""));
    }
}
