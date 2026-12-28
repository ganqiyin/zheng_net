using Microsoft.AspNetCore.Hosting;
using System.Net;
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
/// 返回前按路径注入 <title>、description 与 canonical，便于搜索引擎抓取页面元信息；
/// 可选注入服务端首屏渲染的 appHtml，脚本加载后由 SPA 接管交互。
/// </summary>
public static class PublicUi
{
    private static string _cachedHtml;

    public static ContentResult Page(HttpContext context, string title = null, string description = null,
        string appHtml = null, string appClass = null)
    {
        var template = LoadTemplate(context);
        var seo = BuildSeo(context.Request, title, description);
        var html = template
            .Replace("{{TITLE}}", WebUtility.HtmlEncode(seo.Title))
            .Replace("{{DESCRIPTION}}", WebUtility.HtmlEncode(seo.Description))
            .Replace("{{CANONICAL}}", WebUtility.HtmlEncode(seo.Canonical))
            .Replace("{{APP_CLASS}}", string.IsNullOrWhiteSpace(appClass) ? "wrap" : appClass)
            .Replace("{{APP_CONTENT}}", string.IsNullOrEmpty(appHtml) ? "<div class=\"card\">加载中...</div>" : appHtml);
        return new ContentResult { Content = html, ContentType = "text/html; charset=utf-8" };
    }

    private static string LoadTemplate(HttpContext context)
    {
        if (_cachedHtml != null) return _cachedHtml;
        var env = context.RequestServices.GetRequiredService<IWebHostEnvironment>();
        var path = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "site.html");
        _cachedHtml = File.Exists(path)
            ? File.ReadAllText(path)
            : "<!doctype html><meta charset=\"utf-8\"><h1>zheng CMS</h1><p>site.html not found</p>";
        return _cachedHtml;
    }

    private static (string Title, string Description, string Canonical) BuildSeo(HttpRequest request, string titleOverride = null, string descriptionOverride = null)
    {
        var path = request.Path.HasValue ? request.Path.Value : "/";
        var segments = path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var pageTitle = "首页";
        if (segments.Length == 0)
        {
            pageTitle = "首页";
        }
        else
        {
            var root = segments[0].ToLowerInvariant();
            var section = root switch { "blog" => "博客", "news" => "资讯", "qa" => "问答", _ => null };
            if (section != null)
            {
                pageTitle = section;
                if (segments.Length >= 2)
                {
                    var sub = segments[1].ToLowerInvariant();
                    pageTitle = sub switch
                    {
                        "category" => section + "分类",
                        "tag" => section + "标签",
                        "details" or "article" or "question" => section + "详情",
                        _ => section
                    };
                }
            }
            else if (root == "page") pageTitle = "单页";
            else if (root == "search")
            {
                var keyword = segments.Length > 1 ? Uri.UnescapeDataString(segments[1]) : "";
                pageTitle = string.IsNullOrEmpty(keyword) ? "搜索" : "搜索：" + keyword;
            }
            else if (root == "topic") pageTitle = segments.Length >= 2 && segments[1].Equals("list", StringComparison.OrdinalIgnoreCase) ? "专题列表" : "专题详情";
            else pageTitle = "zheng 内容站点";
        }
        var displayTitle = string.IsNullOrWhiteSpace(titleOverride) ? pageTitle : titleOverride.Trim();
        var title = displayTitle + " - zheng CMS";
        var description = string.IsNullOrWhiteSpace(descriptionOverride)
            ? "zheng CMS 内容站点 - " + displayTitle + "，提供博客、资讯、问答、专题与搜索。"
            : descriptionOverride.Trim();
        var canonical = request.Scheme + "://" + request.Host + (string.IsNullOrEmpty(path) ? "/" : path);
        return (title, description, canonical);
    }
}
