using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Zheng.Common;

/// <summary>操作描述（对应 Swagger @ApiOperation）</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public class ApiOperationAttribute : Attribute
{
    public string Value { get; }

    public ApiOperationAttribute(string value)
    {
        Value = value;
    }
}

/// <summary>
/// JSP/Thymeleaf 视图在 .NET 端统一由内置管理 SPA 承载；
/// 原 GET index/create/update 视图接口返回 admin.html，由前端根据路由渲染表单与表格。
/// </summary>
public static class AdminUi
{
    private static string _cachedHtml;

    public static ContentResult Page(HttpContext context)
    {
        if (_cachedHtml != null)
            return new ContentResult { Content = _cachedHtml, ContentType = "text/html; charset=utf-8" };

        var env = context.RequestServices.GetRequiredService<IWebHostEnvironment>();
        var path = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "admin.html");
        var html = File.Exists(path)
            ? File.ReadAllText(path)
            : "<!doctype html><meta charset=\"utf-8\"><h1>zheng .NET 10</h1><p>admin.html not found</p>";
        _cachedHtml = html;
        return new ContentResult { Content = html, ContentType = "text/html; charset=utf-8" };
    }
}

/// <summary>
/// CMS 公开站点页面渲染器：浏览器（Accept 包含 text/html）访问前台路径时返回 site.html，
/// 由 SPA 消费同一路径的 CMS JSON 接口；API 客户端仍获得 JSON。
/// </summary>
public static class PublicUi
{
    private static string _cachedHtml;

    public static ContentResult Page(HttpContext context)
    {
        if (_cachedHtml != null)
            return new ContentResult { Content = _cachedHtml, ContentType = "text/html; charset=utf-8" };

        var env = context.RequestServices.GetRequiredService<IWebHostEnvironment>();
        var path = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "site.html");
        var html = File.Exists(path)
            ? File.ReadAllText(path)
            : "<!doctype html><meta charset=\"utf-8\"><h1>zheng CMS</h1><p>site.html not found</p>";
        _cachedHtml = html;
        return new ContentResult { Content = html, ContentType = "text/html; charset=utf-8" };
    }
}
