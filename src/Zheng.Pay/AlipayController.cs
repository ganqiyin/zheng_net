using System.Text;
using System.Web;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Zheng.Common;

namespace Zheng.Pay;

/// <summary>
/// 支付宝支付（对应 com.zheng.pay.web.controller.AlipayController）。
/// 签名/验签与网关调用由 <see cref="AlipayService"/> 提供（REST 方式对接支付宝开放平台）。
/// </summary>
public class AlipayController : ControllerBase
{
    private readonly AlipayService _alipayService;

    public AlipayController(IConfiguration configuration)
    {
        _alipayService = new AlipayService(configuration);
    }

    [HttpGet("/alipay/pay/pc")]
    public IActionResult Pc(string outTradeNo, string totalAmount, string subject)
        => BuildPagePay("alipay.trade.page.pay", "FAST_INSTANT_TRADE_PAY", outTradeNo, totalAmount, subject);

    [HttpGet("/alipay/pay/wap")]
    public IActionResult Wap(string outTradeNo, string totalAmount, string subject)
        => BuildPagePay("alipay.trade.wap.pay", "QUICK_WAP_PAY", outTradeNo, totalAmount, subject);

    private IActionResult BuildPagePay(string method, string productCode, string outTradeNo, string totalAmount, string subject)
    {
        if (!_alipayService.IsConfigured)
            return Ok(new PayResult(PayResultConstant.FAILED, "alipay not configured"));
        try
        {
            var parameters = _alipayService.BuildPagePayParameters(method, productCode, outTradeNo, totalAmount, subject);
            return Content(_alipayService.BuildPagePayHtml(parameters), "text/html; charset=utf-8");
        }
        catch (Exception ex)
        {
            return Ok(new PayResult(PayResultConstant.FAILED, "sign error: " + ex.Message));
        }
    }

    [HttpPost("/alipay/notifyUrl")]
    public async Task<IActionResult> NotifyUrlAction()
    {
        if (!_alipayService.CanVerify)
            return Content(PayConstant.FAILED, "text/plain");
        var values = await CollectParametersAsync();
        return Content(_alipayService.Verify(values) ? PayConstant.SUCCESS : PayConstant.FAILED, "text/plain");
    }

    /// <summary>支付宝同步回跳（return_url）验签页面。</summary>
    [HttpGet("/alipay/returnUrl")]
    public IActionResult ReturnUrlAction()
    {
        var values = CollectQueryParameters();
        if (!_alipayService.CanVerify || !_alipayService.Verify(values))
            return Content(BuildResultHtml("支付结果验签失败", null), "text/html; charset=utf-8");
        return Content(BuildResultHtml("支付完成", values), "text/html; charset=utf-8");
    }

    /// <summary>调用 alipay.trade.query 查询订单交易状态（REST 方式）。</summary>
    [HttpGet("/alipay/pay/query")]
    public async Task<BaseResult> Query(string outTradeNo)
    {
        if (!_alipayService.IsConfigured)
            return new PayResult(PayResultConstant.FAILED, "alipay not configured");
        if (string.IsNullOrWhiteSpace(outTradeNo))
            return new PayResult(PayResultConstant.FAILED, "outTradeNo required");
        return await _alipayService.ExecuteAsync("alipay.trade.query", new { out_trade_no = outTradeNo });
    }

    private async Task<Dictionary<string, string>> CollectParametersAsync()
    {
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
        return values;
    }

    private Dictionary<string, string> CollectQueryParameters()
    {
        var values = new Dictionary<string, string>();
        foreach (var kv in Request.Query)
            values[kv.Key] = kv.Value.ToString();
        return values;
    }

    private static string BuildResultHtml(string title, Dictionary<string, string> values)
    {
        var sb = new StringBuilder();
        sb.Append("<!doctype html><meta charset=\"utf-8\"><title>").Append(HttpUtility.HtmlEncode(title)).Append("</title>");
        sb.Append("<h2>").Append(HttpUtility.HtmlEncode(title)).Append("</h2>");
        if (values != null)
        {
            sb.Append("<ul>");
            foreach (var key in new[] { "out_trade_no", "trade_no", "total_amount", "app_id", "subject" })
            {
                if (values.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value))
                    sb.Append("<li>").Append(HttpUtility.HtmlEncode(key)).Append(": ")
                      .Append(HttpUtility.HtmlEncode(value)).Append("</li>");
            }
            sb.Append("</ul>");
        }
        return sb.ToString();
    }
}
