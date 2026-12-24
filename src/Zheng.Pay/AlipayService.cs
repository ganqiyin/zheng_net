using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using Microsoft.Extensions.Configuration;
using Zheng.Common;

namespace Zheng.Pay;

public class AlipayOptions
{
    public string AppId { get; set; } = "";
    public string Gateway { get; set; } = "https://openapi.alipay.com/gateway.do";
    public string RsaPrivateKey { get; set; } = "";
    public string AlipayPublicKey { get; set; } = "";
    public string Charset { get; set; } = "utf-8";
    public string SignType { get; set; } = "RSA2";
    public string ReturnUrl { get; set; } = "";
    public string NotifyUrl { get; set; } = "";
}

/// <summary>
/// 支付宝开放平台 REST 客户端（对应原项目 alipay-sdk-java 的调用点）。
/// 使用 BCL RSA 实现 RSA2（SHA256withRSA）/ RSA（SHA1withRSA）签名与验签，
/// 支持电脑/手机网站支付、异步通知/同步回跳验签以及交易查询接口调用。
/// </summary>
public class AlipayService
{
    private static readonly HttpClient SharedHttpClient = new();
    private readonly HttpClient _httpClient;

    public AlipayOptions Options { get; }

    public AlipayService(IConfiguration configuration, HttpClient httpClient = null)
    {
        Options = new AlipayOptions();
        configuration?.GetSection("Alipay").Bind(Options);
        _httpClient = httpClient ?? SharedHttpClient;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Options.AppId) &&
                                !string.IsNullOrWhiteSpace(Options.RsaPrivateKey);

    public bool CanVerify => !string.IsNullOrWhiteSpace(Options.AlipayPublicKey);

    /// <summary>组装并签名页面跳转类接口参数（如 alipay.trade.page.pay / alipay.trade.wap.pay）。</summary>
    public SortedDictionary<string, string> BuildPagePayParameters(
        string method, string productCode, string outTradeNo = null,
        string totalAmount = null, string subject = null)
    {
        var bizContent = JsonSerializer.Serialize(new
        {
            out_trade_no = string.IsNullOrWhiteSpace(outTradeNo)
                ? "pay2017" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                : outTradeNo,
            total_amount = string.IsNullOrWhiteSpace(totalAmount) ? "0.01" : totalAmount,
            subject = string.IsNullOrWhiteSpace(subject) ? "Iphone6 16G" : subject,
            product_code = productCode
        });

        var parameters = BuildCommonParameters(method, bizContent);
        if (!string.IsNullOrWhiteSpace(Options.NotifyUrl)) parameters["notify_url"] = Options.NotifyUrl;
        if (!string.IsNullOrWhiteSpace(Options.ReturnUrl)) parameters["return_url"] = Options.ReturnUrl;
        SignParameters(parameters);
        return parameters;
    }

    /// <summary>将已签名参数构造成自动提交的 HTML 表单，兼容电脑/手机网站支付跳转。</summary>
    public string BuildPagePayHtml(SortedDictionary<string, string> parameters)
    {
        return "<!doctype html><meta charset=\"utf-8\"><title>alipay</title>" +
               $"<form id=\"f\" method=\"post\" action=\"{Options.Gateway}\">" +
               string.Join("", parameters.Select(kv =>
                   $"<input type=\"hidden\" name=\"{HttpUtility.HtmlAttributeEncode(kv.Key)}\" value=\"{HttpUtility.HtmlAttributeEncode(kv.Value)}\"/>")) +
               "</form><script>document.getElementById('f').submit();</script>";
    }

    public string BuildPagePayUrl(SortedDictionary<string, string> parameters)
    {
        var query = string.Join("&", parameters.Select(kv =>
            $"{HttpUtility.UrlEncode(kv.Key, Encoding.UTF8)}={HttpUtility.UrlEncode(kv.Value, Encoding.UTF8)}"));
        return Options.Gateway + "?" + query;
    }

    /// <summary>对异步通知/同步跳转参数验签（剔除 sign、sign_type 与空值，按键名升序拼接）。</summary>
    public bool Verify(IDictionary<string, string> values, string signTypeOverride = null)
    {
        if (values == null || !CanVerify) return false;
        if (!values.TryGetValue("sign", out var sign) || string.IsNullOrWhiteSpace(sign)) return false;
        var signType = !string.IsNullOrWhiteSpace(signTypeOverride)
            ? signTypeOverride
            : (values.TryGetValue("sign_type", out var st) && !string.IsNullOrWhiteSpace(st) ? st : Options.SignType);
        var content = GetSignContent(values, excludeSignType: true);
        try
        {
            return VerifyData(content, sign, Options.AlipayPublicKey, signType);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 调用支付宝网关接口（REST 表单 POST），返回响应节点内容。
    /// 如 alipay.trade.query：bizContent = { out_trade_no: "..." }。
    /// </summary>
    public async Task<BaseResult> ExecuteAsync(string method, object bizContent)
    {
        if (!IsConfigured) return new BaseResult(PayResultConstant.FAILED.Code, PayResultConstant.FAILED.Message, "alipay not configured");
        if (string.IsNullOrWhiteSpace(method))
            return new BaseResult(PayResultConstant.FAILED.Code, PayResultConstant.FAILED.Message, "method required");

        var json = bizContent is string s ? s : JsonSerializer.Serialize(bizContent ?? new { });
        var parameters = BuildCommonParameters(method, json);
        try
        {
            SignParameters(parameters);
        }
        catch (Exception ex)
        {
            return new BaseResult(PayResultConstant.FAILED.Code, PayResultConstant.FAILED.Message, "sign error: " + ex.Message);
        }

        try
        {
            using var form = new FormUrlEncodedContent(parameters);
            using var response = await _httpClient.PostAsync(Options.Gateway, form);
            var text = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
                return new BaseResult(PayResultConstant.FAILED.Code, PayResultConstant.FAILED.Message, $"alipay http {(int)response.StatusCode}");
            return ParseResponse(method, text);
        }
        catch (Exception ex)
        {
            return new BaseResult(PayResultConstant.FAILED.Code, PayResultConstant.FAILED.Message, "alipay request error: " + ex.Message);
        }
    }

    private BaseResult ParseResponse(string method, string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            var nodeName = method.Replace('.', '_') + "_response";
            JsonElement node;
            if (!root.TryGetProperty(nodeName, out node))
            {
                // 兼容错误响应节点（如 error_response）
                foreach (var prop in root.EnumerateObject())
                {
                    if (prop.Name.EndsWith("_response", StringComparison.Ordinal))
                    {
                        node = prop.Value;
                        break;
                    }
                }
                if (node.ValueKind == JsonValueKind.Undefined)
                    return new BaseResult(PayResultConstant.FAILED.Code, PayResultConstant.FAILED.Message, "invalid alipay response");
            }

            var code = node.TryGetProperty("code", out var codeEl) ? codeEl.GetString() : null;
            var msg = node.TryGetProperty("sub_msg", out var subEl) && subEl.ValueKind == JsonValueKind.String
                ? subEl.GetString()
                : (node.TryGetProperty("msg", out var msgEl) && msgEl.ValueKind == JsonValueKind.String ? msgEl.GetString() : null);

            if (string.Equals(code, "10000", StringComparison.Ordinal))
                return new BaseResult(PayResultConstant.SUCCESS.Code, PayResultConstant.SUCCESS.Message, JsonSerializer.Deserialize<object>(node.GetRawText()));

            return new BaseResult(PayResultConstant.FAILED.Code, PayResultConstant.FAILED.Message, msg ?? "alipay business error");
        }
        catch (Exception ex)
        {
            return new BaseResult(PayResultConstant.FAILED.Code, PayResultConstant.FAILED.Message, "parse error: " + ex.Message);
        }
    }

    private SortedDictionary<string, string> BuildCommonParameters(string method, string bizContent)
    {
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["app_id"] = Options.AppId,
            ["method"] = method,
            ["format"] = "JSON",
            ["charset"] = Options.Charset,
            ["sign_type"] = Options.SignType,
            ["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            ["version"] = "1.0",
            ["biz_content"] = bizContent
        };
        return parameters;
    }

    private void SignParameters(SortedDictionary<string, string> parameters)
    {
        var signContent = GetSignContent(parameters);
        parameters["sign"] = SignData(signContent, Options.RsaPrivateKey, Options.SignType);
    }

    /// <summary>
    /// 拼接待签名/待验签内容：剔除 sign 与空值；异步通知验签时额外剔除 sign_type。
    /// </summary>
    public static string GetSignContent(IEnumerable<KeyValuePair<string, string>> parameters, bool excludeSignType = false)
        => string.Join("&", parameters
            .Where(kv => kv.Key != "sign" && !(excludeSignType && kv.Key == "sign_type") && !string.IsNullOrEmpty(kv.Value))
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => $"{kv.Key}={kv.Value}"));

    public static string SignData(string content, string privateKey, string signType = "RSA2")
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(NormalizePem(privateKey, "PRIVATE KEY"));
        var hash = string.Equals(signType, "RSA", StringComparison.OrdinalIgnoreCase)
            ? HashAlgorithmName.SHA1
            : HashAlgorithmName.SHA256;
        var bytes = rsa.SignData(Encoding.UTF8.GetBytes(content), hash, RSASignaturePadding.Pkcs1);
        return Convert.ToBase64String(bytes);
    }

    public static bool VerifyData(string content, string sign, string publicKey, string signType = "RSA2")
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(NormalizePem(publicKey, "PUBLIC KEY"));
        var hash = string.Equals(signType, "RSA", StringComparison.OrdinalIgnoreCase)
            ? HashAlgorithmName.SHA1
            : HashAlgorithmName.SHA256;
        return rsa.VerifyData(Encoding.UTF8.GetBytes(content), Convert.FromBase64String(sign), hash, RSASignaturePadding.Pkcs1);
    }

    public static string NormalizePem(string key, string label)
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
