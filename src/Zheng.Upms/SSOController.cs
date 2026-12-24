using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Zheng.Common;

namespace Zheng.Upms;

/// <summary>
/// 单点登录管理（对应 com.zheng.upms.server.controller.SSOController）
/// </summary>
public class SSOController : ControllerBase
{
    private readonly UpmsApiService _upmsApiService;
    private readonly UpmsSystemService _upmsSystemService;
    private readonly IUpmsSessionStore _sessionStore;
    private readonly IConfiguration _configuration;

    public SSOController(UpmsApiService upmsApiService, UpmsSystemService upmsSystemService,
        IUpmsSessionStore sessionStore, IConfiguration configuration)
    {
        _upmsApiService = upmsApiService;
        _upmsSystemService = upmsSystemService;
        _sessionStore = sessionStore;
        _configuration = configuration;
    }

    private long SessionTimeoutMs => _configuration.GetValue<long>("Zheng:Upms:SessionTimeoutMs", 1800000);
    private int RememberMeDays => _configuration.GetValue<int>("Zheng:Upms:RememberMeDays", 30);
    private string AppName => _configuration["Zheng:Upms:AppName"] ?? "zheng-upms-server";

    private async Task<string> ParamAsync(string name)
    {
        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync();
            if (form.TryGetValue(name, out var v)) return v.ToString();
        }
        if (Request.Query.TryGetValue(name, out var q)) return q.ToString();
        return null;
    }

    [HttpGet("/sso/index")]
    [ApiOperation("认证中心首页")]
    public async Task<IActionResult> Index(string appid, string backurl)
    {
        if (string.IsNullOrWhiteSpace(appid))
            return BadRequest(new BaseResult(0, "无效访问！", null));
        var system = await _upmsSystemService.SelectUpmsSystemByNameAsync(appid);
        if (system == null)
            return BadRequest(new BaseResult(0, $"未注册的系统:{appid}", null));
        return Redirect($"/sso/login?backurl={Uri.EscapeDataString(backurl ?? "")}");
    }

    [HttpGet("/sso/login")]
    [ApiOperation("登录")]
    public async Task<IActionResult> LoginGet(string backurl)
    {
        var sessionId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (User.Identity?.IsAuthenticated == true && !string.IsNullOrEmpty(sessionId))
        {
            var code = _sessionStore.GetCodeBySession(sessionId);
            if (!string.IsNullOrWhiteSpace(code))
            {
                var username = User.Identity.Name;
                backurl ??= "/";
                backurl += backurl.Contains('?')
                    ? $"&upms_code={code}&upms_username={Uri.EscapeDataString(username ?? "")}"
                    : $"?upms_code={code}&upms_username={Uri.EscapeDataString(username ?? "")}";
                return Redirect(backurl);
            }
        }
        return AdminUi.Page(HttpContext);
    }

    [HttpPost("/sso/login")]
    [EnableRateLimiting("login")]
    [ApiOperation("登录")]
    public async Task<IActionResult> LoginPost()
    {
        var username = await ParamAsync("username");
        var password = await ParamAsync("password");
        var rememberMe = await ParamAsync("rememberMe");
        var backurl = await ParamAsync("backurl");

        if (string.IsNullOrWhiteSpace(username))
            return Ok(new UpmsResult(UpmsResultConstant.EMPTY_USERNAME, "帐号不能为空！"));
        if (string.IsNullOrWhiteSpace(password))
            return Ok(new UpmsResult(UpmsResultConstant.EMPTY_PASSWORD, "密码不能为空！"));

        var sessionId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var existingCode = string.IsNullOrEmpty(sessionId) ? null : _sessionStore.GetCodeBySession(sessionId);

        if (string.IsNullOrWhiteSpace(existingCode))
        {
            var status = await _upmsApiService.AuthenticateAsync(username, password);
            switch (status)
            {
                case LoginStatus.InvalidUsername:
                    return Ok(new UpmsResult(UpmsResultConstant.INVALID_USERNAME, "帐号不存在！"));
                case LoginStatus.InvalidPassword:
                    return Ok(new UpmsResult(UpmsResultConstant.INVALID_PASSWORD, "密码错误！"));
                case LoginStatus.LockedAccount:
                    return Ok(new UpmsResult(UpmsResultConstant.INVALID_ACCOUNT, "帐号已锁定！"));
            }

            sessionId = Guid.NewGuid().ToString("N");
            _sessionStore.Create(sessionId, username,
                Request.Headers["User-Agent"].FirstOrDefault(),
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                SessionTimeoutMs);

            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, username),
                new(ClaimTypes.NameIdentifier, sessionId)
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);
            var remember = string.Equals(rememberMe, "true", StringComparison.OrdinalIgnoreCase) || rememberMe == "1";
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal,
                new AuthenticationProperties { IsPersistent = remember, ExpiresUtc = DateTimeOffset.UtcNow.AddDays(RememberMeDays) });

            _sessionStore.IssueCode(sessionId, (int)(SessionTimeoutMs / 1000));
        }

        if (string.IsNullOrWhiteSpace(backurl))
        {
            var system = await _upmsSystemService.SelectUpmsSystemByNameAsync(AppName);
            backurl = system?.Basepath ?? "/";
        }
        return Ok(new UpmsResult(UpmsResultConstant.SUCCESS, backurl));
    }

    [HttpPost("/sso/code")]
    [ApiOperation("校验code")]
    public async Task<IActionResult> Code()
    {
        var codeParam = await ParamAsync("code");
        if (string.IsNullOrWhiteSpace(codeParam) || !_sessionStore.ValidateCode(codeParam))
            return Ok(new UpmsResult(UpmsResultConstant.FAILED, "无效code"));
        return Ok(new UpmsResult(UpmsResultConstant.SUCCESS, codeParam));
    }

    [HttpGet("/sso/logout")]
    [ApiOperation("退出登录")]
    public async Task<IActionResult> Logout()
    {
        var sessionId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!string.IsNullOrEmpty(sessionId)) _sessionStore.Remove(sessionId);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        var redirectUrl = Request.Headers["Referer"].FirstOrDefault() ?? "/";
        return Redirect(redirectUrl);
    }
}
