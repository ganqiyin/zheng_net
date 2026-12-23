using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Zheng.Common;

namespace Zheng.Upms;

/// <summary>
/// 权限校验特性，对应 Shiro @RequiresPermissions。
/// 权限来源：用户角色权限 ∪ 用户增权限 - 用户减权限（见 UpmsApiService）。
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
public class RequiresPermissionsAttribute : Attribute, IAsyncAuthorizationFilter
{
    public string Value { get; }

    public RequiresPermissionsAttribute(string value)
    {
        Value = value;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        if (http.User?.Identity?.IsAuthenticated != true)
        {
            context.Result = new ObjectResult(new BaseResult(401, "未登录", null)) { StatusCode = 401 };
            return;
        }
        var api = http.RequestServices.GetRequiredService<UpmsApiService>();
        var permissions = await api.GetPermissionsByUsernameAsync(http.User.Identity.Name);
        if (!permissions.Contains(Value))
        {
            context.Result = new ObjectResult(new BaseResult(403, "无权限", Value)) { StatusCode = 403 };
        }
    }
}

/// <summary>
/// 操作日志过滤器，对应 Upms client 的 LogAspect。
/// 记录 /manage 请求的控制器操作到 upms_log。
/// </summary>
public class UpmsLogActionFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var path = http.Request.Path.Value ?? "";
        var shouldLog = path.StartsWith("/manage", StringComparison.OrdinalIgnoreCase);
        var startTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var executedContext = await next();
        if (!shouldLog) return;

        try
        {
            var db = http.RequestServices.GetRequiredService<Zheng.Data.ZhengDbContext>();
            var api = http.RequestServices.GetRequiredService<UpmsApiService>();
            var descriptor = context.ActionDescriptor as Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor;
            var log = new Zheng.Data.Entities.UpmsLog
            {
                Username = http.User?.Identity?.IsAuthenticated == true ? http.User.Identity.Name : null,
                StartTime = startTime,
                SpendTime = (int)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - startTime),
                BasePath = RequestUtil.GetBasePath(http.Request),
                Ip = RequestUtil.GetIpAddr(http),
                Method = http.Request.Method,
                Parameter = http.Request.Method == "GET" ? http.Request.QueryString.Value : BuildFormParameter(http),
                UserAgent = http.Request.Headers["User-Agent"].FirstOrDefault(),
                Uri = http.Request.Path,
                Url = $"{RequestUtil.GetBasePath(http.Request)}{http.Request.Path}{http.Request.QueryString}",
                Result = executedContext.Result is ObjectResult o
                    ? System.Text.Json.JsonSerializer.Serialize(o.Value, JsonOptions)
                    : (executedContext.Exception?.Message ?? ""),
                Description = descriptor?.MethodInfo.GetCustomAttributes(typeof(ApiOperationAttribute), false)
                    .OfType<ApiOperationAttribute>().FirstOrDefault()?.Value,
                Permissions = descriptor?.MethodInfo.GetCustomAttributes(typeof(RequiresPermissionsAttribute), false)
                    .OfType<RequiresPermissionsAttribute>().FirstOrDefault()?.Value
            };
            await api.InsertUpmsLogSelectiveAsync(log);
        }
        catch
        {
            // 日志记录失败不影响业务请求
        }
    }

    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static string BuildFormParameter(HttpContext http)
    {
        if (http.Request.HasFormContentType)
        {
            return string.Join("&", http.Request.Form.Select(kv => $"{kv.Key}={kv.Value}"));
        }
        return "";
    }
}
