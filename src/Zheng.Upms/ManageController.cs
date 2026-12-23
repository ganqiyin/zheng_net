using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Zheng.Common;
using Zheng.Data.Entities;

namespace Zheng.Upms;

[Authorize]
public abstract class UpmsManageBaseController : ControllerBase
{
    protected IActionResult Spa() => AdminUi.Page(HttpContext);

    protected static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    protected static bool IsBlank(string s) => string.IsNullOrWhiteSpace(s);

    protected async Task<string> FormValueAsync(string name)
    {
        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync();
            if (form.TryGetValue(name, out var v)) return v.ToString();
        }
        if (Request.Query.TryGetValue(name, out var q)) return q.ToString();
        return null;
    }

    protected async Task<List<PermissionCheckDto>> ReadDatasAsync()
    {
        var json = await FormValueAsync("datas") ?? "[]";
        return JsonSerializer.Deserialize<List<PermissionCheckDto>>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<PermissionCheckDto>();
    }

    protected static bool IsAjax(HttpRequest request)
        => string.Equals(request.Headers["X-Requested-With"].FirstOrDefault(), "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);
}

/// <summary>后台首页（对应 Upms ManageController）</summary>
[Authorize]
public class ManageController : UpmsManageBaseController
{
    [HttpGet("/manage/index")]
    [ApiOperation("后台首页")]
    public IActionResult Index() => Spa();
}
