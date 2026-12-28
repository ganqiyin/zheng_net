using Microsoft.AspNetCore.Mvc;
using Zheng.Common;
using Zheng.Data;
using Zheng.Data.Entities;

namespace Zheng.Ucenter;

/// <summary>ucenter 系统接口结果常量（对应 UcenterResultConstant）</summary>
public static class UcenterResultConstant
{
    public static readonly (int Code, string Message) FAILED = (0, "failed");
    public static readonly (int Code, string Message) SUCCESS = (1, "success");
}

public class UcenterResult : BaseResult
{
    public UcenterResult((int Code, string Message) constant, object data)
        : base(constant.Code, constant.Message, data) { }
}

public class UcenterOauthService : BaseService<UcenterOauth>
{
    public UcenterOauthService(ZhengDbContext db) : base(db) { }
}

public class UcenterUserService : BaseService<UcenterUser>
{
    public UcenterUserService(ZhengDbContext db) : base(db) { }
}

public class UcenterUserDetailsService : BaseService<UcenterUserDetails>
{
    public UcenterUserDetailsService(ZhengDbContext db) : base(db) { }
}

public class UcenterUserLogService : BaseService<UcenterUserLog>
{
    public UcenterUserLogService(ZhengDbContext db) : base(db) { }
}

public class UcenterUserOauthService : BaseService<UcenterUserOauth>
{
    public UcenterUserOauthService(ZhengDbContext db) : base(db) { }
}

/// <summary>
/// 注册/登录控制器（对应 com.zheng.ucenter.web.controller.SignController）。
/// 原项目该控制器为演示桩实现，POST signup/signin 直接返回成功；此处保持一致，
/// 同时提供 UcenterUserService 供扩展真实注册登录逻辑。
/// </summary>
public class SignController : ControllerBase
{
    private readonly UcenterUserService _userService;

    public SignController(UcenterUserService userService)
    {
        _userService = userService;
    }

    [HttpGet("/signup")]
    public IActionResult SignupGet() => Content(
        "<!doctype html><meta charset=\"utf-8\"><title>注册</title><h2>用户注册</h2>" +
        "<form method=\"post\" action=\"/signup\"><input name=\"nickname\" placeholder=\"昵称\"> " +
        "<input name=\"password\" type=\"password\" placeholder=\"密码\"> <button type=\"submit\">注册</button></form>",
        "text/html; charset=utf-8");

    [HttpPost("/signup")]
    public async Task<object> SignupPost()
    {
        string nickname = null, password = null;
        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync();
            nickname = form["nickname"];
            password = form["password"];
        }
        // 原项目为桩实现：无参数时返回成功；提供昵称+密码时校验并写入 ucenter_user
        if (string.IsNullOrWhiteSpace(nickname) || string.IsNullOrWhiteSpace(password))
            return new UcenterResult(UcenterResultConstant.SUCCESS, "");
        nickname = nickname.Trim();
        var validator = new Validator()
            .Length(nickname, 1, 20, "昵称")
            .Length(password, 5, 32, "密码");
        if (!validator.IsSuccess)
            return new UcenterResult(UcenterResultConstant.FAILED, validator.Errors);
        var exists = await _userService.SelectFirstAsync(u => u.Nickname == nickname);
        if (exists != null)
            return new UcenterResult(UcenterResultConstant.FAILED, "昵称已存在！");
        var salt = Guid.NewGuid().ToString("N");
        var user = new UcenterUser
        {
            Nickname = nickname,
            Salt = salt,
            Password = MD5Util.md5(password + salt),
            CreateTime = DateTime.Now,
            CreateIp = RequestUtil.GetIpAddr(HttpContext)
        };
        await _userService.InsertSelectiveAsync(user);
        return new UcenterResult(UcenterResultConstant.SUCCESS, user.UserId);
    }

    [HttpGet("/signin")]
    public IActionResult SigninGet() => Content(
        "<!doctype html><meta charset=\"utf-8\"><title>登录</title><h2>用户登录</h2>" +
        "<form method=\"post\" action=\"/signin\"><input name=\"nickname\" placeholder=\"昵称\"> " +
        "<input name=\"password\" type=\"password\" placeholder=\"密码\"> <button type=\"submit\">登录</button></form>",
        "text/html; charset=utf-8");

    [HttpPost("/signin")]
    public async Task<object> SigninPost()
    {
        string nickname = null, password = null;
        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync();
            nickname = form["nickname"];
            password = form["password"];
        }
        // 无参数时保持原桩实现返回成功；提供昵称+密码时校验 ucenter_user
        if (string.IsNullOrWhiteSpace(nickname) || string.IsNullOrWhiteSpace(password))
            return new UcenterResult(UcenterResultConstant.SUCCESS, "");
        nickname = nickname.Trim();
        var user = await _userService.SelectFirstAsync(u => u.Nickname == nickname);
        if (user == null)
            return new UcenterResult(UcenterResultConstant.FAILED, "帐号不存在！");
        if (!string.Equals(user.Password, MD5Util.md5(password + user.Salt), StringComparison.OrdinalIgnoreCase))
            return new UcenterResult(UcenterResultConstant.FAILED, "密码错误！");
        return new UcenterResult(UcenterResultConstant.SUCCESS, user.UserId);
    }

    [HttpGet("/signout")]
    public string Signout() => "signout";

    [HttpGet("/password_reset")]
    public IActionResult PasswordReset() => Content(
        "<!doctype html><meta charset=\"utf-8\"><title>找回密码</title><h2>找回密码</h2><p>password_reset</p>",
        "text/html; charset=utf-8");
}
