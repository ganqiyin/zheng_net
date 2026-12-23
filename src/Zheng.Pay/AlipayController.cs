using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace Zheng.Pay;

/// <summary>
/// 支付宝支付（对应 com.zheng.pay.web.controller.AlipayController）。
/// 原项目依赖 alipay-sdk-java；.NET 端以 BCL RSA2 签名实现电脑网站/手机网站支付与异步通知验签。
/// </summary>
public class AlipayController : ControllerBase
{
    private readonly IConfiguration _configuration;

    public AlipayController(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private string AppId => _configuration["Alipay:AppId"];
    private string Gateway => _configuration["Alipay:Gateway"] ?? "https://openapi.alipay.com/gateway.do";
    private string PrivateKey => _configuration["Alipay:RsaPrivateKey"];
    private string AlipayPublicKey => _configuration["Alipay:AlipayPublicKey"];
    private string Charset => _configuration["Alipay:Charset"] ?? "utf-8";
    private string SignType => _configuration["Alipay:SignType"] ?? "RSA2";
    private string ReturnUrl => _configuration["Alipay:ReturnUrl"];
    private string NotifyUrl => _configuration["Alipay:NotifyUrl"];

    [HttpGet("/alipay/pay/pc")]
    public IActionResult Pc() => BuildPagePay("alipay.trade.page.pay", "FAST_INSTANT_TRADE_PAY");

    [HttpGet("/alipay/pay/wap")]
    public IActionResult Wap() => BuildPagePay("alipay.trade.wap.pay", "QUICK_WAP_PAY");

    private IActionResult BuildPagePay(string method, string productCode)
    {
        if (string.IsNullOrWhiteSpace(AppId) || string.IsNullOrWhiteSpace(PrivateKey))
            return Ok(new PayResult(PayResultConstant.FAILED, "alipay not configured"));

        var bizContent = JsonSerializer.Serialize(new
        {
            out_trade_no = "pay2017" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            total_amount = "0.01",
            subject = "Iphone6 16G",
            product_code = productCode
        });

        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["app_id"] = AppId,
            ["method"] = method,
            ["format"] = "JSON",
            ["charset"] = Charset,
            ["sign_type"] = SignType,
            ["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            ["version"] = "1.0",
            ["biz_content"] = bizContent
        };
        if (!string.IsNullOrWhiteSpace(NotifyUrl)) parameters["notify_url"] = NotifyUrl;
        if (!string.IsNullOrWhiteSpace(ReturnUrl)) parameters["return_url"] = ReturnUrl;

        try
        {
            var signContent = string.Join("&", parameters.Select(kv => $"{kv.Key}={kv.Value}"));
            parameters["sign"] = SignData(signContent, PrivateKey);
        }
        catch (Exception ex)
        {
            return Ok(new PayResult(PayResultConstant.FAILED, "sign error: " + ex.Message));
        }

        var query = string.Join("&", parameters.Select(kv =>
            $"{HttpUtility.UrlEncode(kv.Key, Encoding.UTF8)}={HttpUtility.UrlEncode(kv.Value, Encoding.UTF8)}"));
        var url = Gateway + "?" + query;
        var html = $"<!doctype html><meta charset=\"utf-8\"><title>alipay</title>" +
                   $"<form id=\"f\" method=\"post\" action=\"{Gateway}\">" +
                   string.Join("", parameters.Select(kv =>
                       $"<input type=\"hidden\" name=\"{HttpUtility.HtmlAttributeEncode(kv.Key)}\" value=\"{HttpUtility.HtmlAttributeEncode(kv.Value)}\"/>")) +
                   "</form><script>document.getElementById('f').submit();</script>";
        return Content(html, "text/html; charset=utf-8");
    }

    [HttpPost("/alipay/notifyUrl")]
    public async Task<IActionResult> NotifyUrlAction()
    {
        if (string.IsNullOrWhiteSpace(AlipayPublicKey))
            return Content(PayConstant.FAILED, "text/plain");
        var values = new Dictionary<string, string>();
        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync();
            foreach (var kv in form) values[kv.Key] = kv.Value.ToString();
        }
        foreach (var kv in Request.Query)
        {
            if (!values.ContainsKey(kv.Key)) values[kv.Key] = kv.Value.ToString();
        }
        if (!values.TryGetValue("sign", out var sign) || string.IsNullOrWhiteSpace(sign))
            return Content(PayConstant.FAILED, "text/plain");
        var signType = values.TryGetValue("sign_type", out var st) ? st : null;
        var content = string.Join("&", values
            .Where(kv => kv.Key != "sign" && kv.Key != "sign_type")
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => $"{kv.Key}={kv.Value}"));
        try
        {
            if (VerifyData(content, sign, AlipayPublicKey, signType))
                return Content(PayConstant.SUCCESS, "text/plain");
        }
        catch
        {
            // 验签异常按失败处理
        }
        return Content(PayConstant.FAILED, "text/plain");
    }

    private static string SignData(string content, string privateKey)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(NormalizePem(privateKey, "PRIVATE KEY"));
        var bytes = rsa.SignData(Encoding.UTF8.GetBytes(content), HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        return Convert.ToBase64String(bytes);
    }

    private static bool VerifyData(string content, string sign, string publicKey, string signType)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(NormalizePem(publicKey, "PUBLIC KEY"));
        var hash = string.Equals(signType, "RSA", StringComparison.OrdinalIgnoreCase)
            ? HashAlgorithmName.SHA1
            : HashAlgorithmName.SHA256;
        return rsa.VerifyData(Encoding.UTF8.GetBytes(content), Convert.FromBase64String(sign),
            hash, RSASignaturePadding.Pkcs1);
    }

    private static string NormalizePem(string key, string label)
    {
        if (key.Contains("BEGIN", StringComparison.Ordinal)) return key;
        var cleaned = key.Replace(" ", "").Replace("\r", "").Replace("\n", "");
        var sb = new StringBuilder();
        sb.Append("-----BEGIN ").Append(label).Append("-----\n");
        for (var i = 0; i < cleaned.Length; i += 64)
            sb.Append(cleaned, i, Math.Min(64, cleaned.Length - i)).Append('\n');
        sb.Append("-----END ").Append(label).Append("-----\n");
        return sb.ToString();
    }
}
