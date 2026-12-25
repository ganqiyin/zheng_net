using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zheng.Common;
using Zheng.Data.Entities;

namespace Zheng.Upms;

[Authorize]
public class UpmsUserController : UpmsManageBaseController
{
    private readonly UpmsUserService _upmsUserService;
    private readonly UpmsRoleService _upmsRoleService;
    private readonly UpmsOrganizationService _upmsOrganizationService;
    private readonly UpmsUserOrganizationService _upmsUserOrganizationService;
    private readonly UpmsUserRoleService _upmsUserRoleService;
    private readonly UpmsUserPermissionService _upmsUserPermissionService;
    private readonly Zheng.Data.ZhengDbContext _db;

    public UpmsUserController(UpmsUserService upmsUserService, UpmsRoleService upmsRoleService,
        UpmsOrganizationService upmsOrganizationService, UpmsUserOrganizationService upmsUserOrganizationService,
        UpmsUserRoleService upmsUserRoleService, UpmsUserPermissionService upmsUserPermissionService,
        Zheng.Data.ZhengDbContext db)
    {
        _upmsUserService = upmsUserService;
        _upmsRoleService = upmsRoleService;
        _upmsOrganizationService = upmsOrganizationService;
        _upmsUserOrganizationService = upmsUserOrganizationService;
        _upmsUserRoleService = upmsUserRoleService;
        _upmsUserPermissionService = upmsUserPermissionService;
        _db = db;
    }

    [HttpGet("/manage/user/index")]
    [RequiresPermissions("upms:user:read")]
    [ApiOperation("用户首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/user/organization/{id:int}")]
    [RequiresPermissions("upms:user:organization")]
    [ApiOperation("用户组织")]
    public async Task<IActionResult> OrganizationGet(int id)
    {
        if (IsAjax(Request))
        {
            var organizations = await _upmsOrganizationService.SelectListAsync(null, "organizationId", "asc");
            var userOrganizations = await _db.UpmsUserOrganizations.AsNoTracking()
                .Where(uo => uo.UserId == id).Select(uo => uo.OrganizationId).ToListAsync();
            return Ok(new { organizations, userOrganizations });
        }
        return Spa();
    }

    [HttpPost("/manage/user/organization/{id:int}")]
    [RequiresPermissions("upms:user:organization")]
    [ApiOperation("用户组织")]
    public async Task<object> OrganizationPost(int id)
    {
        var organizationIds = Request.HasFormContentType
            ? Request.Form["organizationId"].Where(v => v != null).Select(v => v!).ToArray()
            : Array.Empty<string>();
        await _upmsUserOrganizationService.OrganizationAsync(organizationIds, id);
        return new UpmsResult(UpmsResultConstant.SUCCESS, "");
    }

    [HttpGet("/manage/user/role/{id:int}")]
    [RequiresPermissions("upms:user:role")]
    [ApiOperation("用户角色")]
    public async Task<IActionResult> RoleGet(int id)
    {
        if (IsAjax(Request))
        {
            var roles = await _upmsRoleService.SelectListAsync(null, "roleId", "asc");
            var userRoles = await _db.UpmsUserRoles.AsNoTracking()
                .Where(ur => ur.UserId == id && ur.RoleId != null).Select(ur => ur.RoleId!.Value).ToListAsync();
            return Ok(new { roles, userRoles });
        }
        return Spa();
    }

    [HttpPost("/manage/user/role/{id:int}")]
    [RequiresPermissions("upms:user:role")]
    [ApiOperation("用户角色")]
    public async Task<object> RolePost(int id)
    {
        var roleIds = Request.HasFormContentType
            ? Request.Form["roleId"].Where(v => v != null).Select(v => v!).ToArray()
            : Array.Empty<string>();
        await _upmsUserRoleService.RoleAsync(roleIds, id);
        return new UpmsResult(UpmsResultConstant.SUCCESS, "");
    }

    [HttpGet("/manage/user/permission/{id:int}")]
    [RequiresPermissions("upms:user:permission")]
    [ApiOperation("用户权限")]
    public IActionResult PermissionGet(int id) => Spa();

    [HttpPost("/manage/user/permission/{id:int}")]
    [RequiresPermissions("upms:user:permission")]
    [ApiOperation("用户权限")]
    public async Task<object> PermissionPost(int id)
    {
        var datas = await ReadDatasAsync();
        await _upmsUserPermissionService.PermissionAsync(datas, id);
        return new UpmsResult(UpmsResultConstant.SUCCESS, datas.Count);
    }

    [HttpGet("/manage/user/list")]
    [RequiresPermissions("upms:user:read")]
    [ApiOperation("用户列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string search = "", string sort = null, string order = null)
    {
        var query = _db.UpmsUsers.AsNoTracking().AsQueryable();
        if (!IsBlank(search))
            query = query.Where(u => (u.Realname != null && u.Realname.Contains(search)) ||
                                     (u.Username != null && u.Username.Contains(search)));
        var total = await query.LongCountAsync();
        query = SortHelper.Apply(query, sort, order);
        // 列表响应脱敏：不返回 password / salt 等凭证字段
        var rows = await query.Skip(Math.Max(0, offset)).Take(limit > 0 ? limit : 10)
            .Select(u => new
            {
                u.UserId,
                u.Username,
                u.Realname,
                u.Avatar,
                u.Phone,
                u.Email,
                u.Sex,
                u.Locked,
                u.Ctime
            })
            .ToListAsync();
        return new { rows, total };
    }

    [HttpGet("/manage/user/create")]
    [RequiresPermissions("upms:user:create")]
    [ApiOperation("新增用户")]
    public IActionResult CreateGet() => Spa();

    [HttpPost("/manage/user/create")]
    [RequiresPermissions("upms:user:create")]
    [ApiOperation("新增用户")]
    public async Task<object> Create(UpmsUser upmsUser)
    {
        var validator = new Validator()
            .Length(upmsUser.Username, 1, 20, "帐号")
            .Length(upmsUser.Password, 5, 32, "密码")
            .NotNull(upmsUser.Realname, "姓名");
        if (!validator.IsSuccess)
            return new UpmsResult(UpmsResultConstant.INVALID_LENGTH, validator.Errors);

        var time = NowMs();
        var salt = Guid.NewGuid().ToString("N");
        upmsUser.Salt = salt;
        upmsUser.Password = MD5Util.md5(upmsUser.Password + upmsUser.Salt);
        upmsUser.Ctime = time;
        var created = await _upmsUserService.CreateUserAsync(upmsUser);
        if (created == null)
            return new UpmsResult(UpmsResultConstant.FAILED, "帐号名已存在！");
        return new UpmsResult(UpmsResultConstant.SUCCESS, 1);
    }

    [HttpGet("/manage/user/delete/{ids}")]
    [RequiresPermissions("upms:user:delete")]
    [ApiOperation("删除用户")]
    public async Task<object> Delete(string ids)
    {
        var count = await _upmsUserService.DeleteByPrimaryKeysAsync(ids);
        return new UpmsResult(UpmsResultConstant.SUCCESS, count);
    }

    [HttpGet("/manage/user/update/{id:int}")]
    [RequiresPermissions("upms:user:update")]
    [ApiOperation("修改用户")]
    public IActionResult UpdateGet(int id) => Spa();

    [HttpPost("/manage/user/update/{id:int}")]
    [RequiresPermissions("upms:user:update")]
    [ApiOperation("修改用户")]
    public async Task<object> Update(int id, UpmsUser upmsUser)
    {
        var validator = new Validator()
            .Length(upmsUser.Username, 1, 20, "帐号")
            .NotNull(upmsUser.Realname, "姓名");
        if (!validator.IsSuccess)
            return new UpmsResult(UpmsResultConstant.INVALID_LENGTH, validator.Errors);
        upmsUser.Password = null; // 不允许直接改密码
        upmsUser.UserId = id;
        var count = await _upmsUserService.UpdateByPrimaryKeySelectiveAsync(upmsUser);
        return new UpmsResult(UpmsResultConstant.SUCCESS, count);
    }
}

/// <summary>基于 EF 的排序辅助（替代 MyBatis Example.orderByClause）</summary>
public static class SortHelper
{
    public static IQueryable<T> Apply<T>(IQueryable<T> query, string sort, string order)
    {
        var props = typeof(T).GetProperties();
        var prop = string.IsNullOrWhiteSpace(sort) ? null : props.FirstOrDefault(p =>
            string.Equals(p.Name, sort, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(StringUtil.HumpToLine(p.Name), sort, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(p.Name.Replace("_", ""), sort.Replace("_", ""), StringComparison.OrdinalIgnoreCase));
        if (prop != null)
        {
            var lambda = BuildLambda<T>(prop);
            return string.Equals(order, "desc", StringComparison.OrdinalIgnoreCase)
                ? query.OrderByDescending(lambda)
                : query.OrderBy(lambda);
        }
        // 未指定排序或排序字段非法时按主键升序，保证分页结果稳定
        var keyProp = props.FirstOrDefault(p => p.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.KeyAttribute), true).Length > 0)
            ?? props.FirstOrDefault(p => string.Equals(p.Name, "Id", StringComparison.OrdinalIgnoreCase))
            ?? props.FirstOrDefault(p => p.Name.EndsWith("Id", StringComparison.OrdinalIgnoreCase));
        return keyProp == null ? query : query.OrderBy(BuildLambda<T>(keyProp));
    }

    private static System.Linq.Expressions.Expression<Func<T, object>> BuildLambda<T>(System.Reflection.PropertyInfo prop)
    {
        var param = System.Linq.Expressions.Expression.Parameter(typeof(T), "x");
        var body = System.Linq.Expressions.Expression.Property(param, prop);
        return System.Linq.Expressions.Expression.Lambda<Func<T, object>>(
            System.Linq.Expressions.Expression.Convert(body, typeof(object)), param);
    }
}
