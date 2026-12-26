using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zheng.Common;
using Zheng.Data.Entities;

namespace Zheng.Upms;

[Authorize]
public class UpmsOrganizationController : UpmsManageBaseController
{
    private readonly UpmsOrganizationService _service;
    public UpmsOrganizationController(UpmsOrganizationService service) => _service = service;

    [HttpGet("/manage/organization/index")]
    [RequiresPermissions("upms:organization:read")]
    [ApiOperation("组织首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/organization/list")]
    [RequiresPermissions("upms:organization:read")]
    [ApiOperation("组织列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string search = "", string sort = null, string order = null)
    {
        if (!IsBlank(search))
        {
            var rows = await _service.SelectByOffsetAsync(offset, limit, o => o.Name.Contains(search), sort, order);
            var total = await _service.CountAsync(o => o.Name.Contains(search));
            return new { rows, total };
        }
        var allRows = await _service.SelectByOffsetAsync(offset, limit, null, sort, order);
        return new { rows = allRows, total = await _service.CountAsync() };
    }

    [HttpGet("/manage/organization/create")]
    [RequiresPermissions("upms:organization:create")]
    [ApiOperation("新增组织")]
    public IActionResult CreateGet() => Spa();

    [HttpPost("/manage/organization/create")]
    [RequiresPermissions("upms:organization:create")]
    [ApiOperation("新增组织")]
    public async Task<object> Create(UpmsOrganization entity)
    {
        var validator = new Validator().Length(entity.Name, 1, 20, "名称");
        if (!validator.IsSuccess) return new UpmsResult(UpmsResultConstant.INVALID_LENGTH, validator.Errors);
        entity.Ctime = NowMs();
        var count = await _service.InsertSelectiveAsync(entity);
        return new UpmsResult(UpmsResultConstant.SUCCESS, count);
    }

    [HttpGet("/manage/organization/delete/{ids}")]
    [RequiresPermissions("upms:organization:delete")]
    [ApiOperation("删除组织")]
    public async Task<object> Delete(string ids)
        => new UpmsResult(UpmsResultConstant.SUCCESS, await _service.DeleteByPrimaryKeysAsync(ids));

    [HttpGet("/manage/organization/update/{id:int}")]
    [RequiresPermissions("upms:organization:update")]
    [ApiOperation("修改组织")]
    public IActionResult UpdateGet(int id) => Spa();

    [HttpPost("/manage/organization/update/{id:int}")]
    [RequiresPermissions("upms:organization:update")]
    [ApiOperation("修改组织")]
    public async Task<object> Update(int id, UpmsOrganization entity)
    {
        var validator = new Validator().Length(entity.Name, 1, 20, "名称");
        if (!validator.IsSuccess) return new UpmsResult(UpmsResultConstant.INVALID_LENGTH, validator.Errors);
        entity.OrganizationId = id;
        var count = await _service.UpdateByPrimaryKeySelectiveAsync(entity);
        return new UpmsResult(UpmsResultConstant.SUCCESS, count);
    }
}

[Authorize]
public class UpmsRoleController : UpmsManageBaseController
{
    private readonly UpmsRoleService _service;
    private readonly UpmsRolePermissionService _rolePermissionService;
    public UpmsRoleController(UpmsRoleService service, UpmsRolePermissionService rolePermissionService)
    {
        _service = service;
        _rolePermissionService = rolePermissionService;
    }

    [HttpGet("/manage/role/index")]
    [RequiresPermissions("upms:role:read")]
    [ApiOperation("角色首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/role/permission/{id:int}")]
    [RequiresPermissions("upms:role:permission")]
    [ApiOperation("角色权限")]
    public IActionResult PermissionGet(int id) => Spa();

    [HttpPost("/manage/role/permission/{id:int}")]
    [RequiresPermissions("upms:role:permission")]
    [ApiOperation("角色权限")]
    public async Task<object> PermissionPost(int id)
    {
        var datas = await ReadDatasAsync();
        var result = await _rolePermissionService.RolePermissionAsync(datas, id);
        return new UpmsResult(UpmsResultConstant.SUCCESS, result);
    }

    [HttpGet("/manage/role/list")]
    [RequiresPermissions("upms:role:read")]
    [ApiOperation("角色列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string search = "", string sort = null, string order = null)
    {
        if (!IsBlank(search))
        {
            var rows = await _service.SelectByOffsetAsync(offset, limit, r => r.Title.Contains(search), sort, order);
            var total = await _service.CountAsync(r => r.Title.Contains(search));
            return new { rows, total };
        }
        return new { rows = await _service.SelectByOffsetAsync(offset, limit, null, sort, order), total = await _service.CountAsync() };
    }

    [HttpGet("/manage/role/create")]
    [RequiresPermissions("upms:role:create")]
    [ApiOperation("新增角色")]
    public IActionResult CreateGet() => Spa();

    [HttpPost("/manage/role/create")]
    [RequiresPermissions("upms:role:create")]
    [ApiOperation("新增角色")]
    public async Task<object> Create(UpmsRole entity)
    {
        var validator = new Validator().Length(entity.Name, 1, 20, "名称").Length(entity.Title, 1, 20, "标题");
        if (!validator.IsSuccess) return new UpmsResult(UpmsResultConstant.INVALID_LENGTH, validator.Errors);
        var time = NowMs();
        entity.Ctime = time;
        entity.Orders = time;
        return new UpmsResult(UpmsResultConstant.SUCCESS, await _service.InsertSelectiveAsync(entity));
    }

    [HttpGet("/manage/role/delete/{ids}")]
    [RequiresPermissions("upms:role:delete")]
    [ApiOperation("删除角色")]
    public async Task<object> Delete(string ids)
        => new UpmsResult(UpmsResultConstant.SUCCESS, await _service.DeleteByPrimaryKeysAsync(ids));

    [HttpGet("/manage/role/update/{id:int}")]
    [RequiresPermissions("upms:role:update")]
    [ApiOperation("修改角色")]
    public IActionResult UpdateGet(int id) => Spa();

    [HttpPost("/manage/role/update/{id:int}")]
    [RequiresPermissions("upms:role:update")]
    [ApiOperation("修改角色")]
    public async Task<object> Update(int id, UpmsRole entity)
    {
        var validator = new Validator().Length(entity.Name, 1, 20, "名称").Length(entity.Title, 1, 20, "标题");
        if (!validator.IsSuccess) return new UpmsResult(UpmsResultConstant.INVALID_LENGTH, validator.Errors);
        entity.RoleId = id;
        return new UpmsResult(UpmsResultConstant.SUCCESS, await _service.UpdateByPrimaryKeySelectiveAsync(entity));
    }
}

[Authorize]
public class UpmsPermissionController : UpmsManageBaseController
{
    private readonly UpmsPermissionService _service;
    private readonly Zheng.Data.ZhengDbContext _db;
    public UpmsPermissionController(UpmsPermissionService service, Zheng.Data.ZhengDbContext db)
    {
        _service = service;
        _db = db;
    }

    [HttpGet("/manage/permission/index")]
    [RequiresPermissions("upms:permission:read")]
    [ApiOperation("权限首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/permission/list")]
    [RequiresPermissions("upms:permission:read")]
    [ApiOperation("权限列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string search = "", int type = 0, int systemId = 0,
        string sort = null, string order = null)
    {
        var query = _db.UpmsPermissions.AsNoTracking().AsQueryable();
        if (type != 0) query = query.Where(p => p.Type == (sbyte)type);
        if (systemId != 0) query = query.Where(p => p.SystemId == systemId);
        if (!IsBlank(search)) query = query.Where(p => p.Name.Contains(search));
        var total = await query.LongCountAsync();
        query = SortHelper.Apply(query, sort, order);
        var rows = await query.Skip(Math.Max(0, offset)).Take(limit > 0 ? limit : 10).ToListAsync();
        return new { rows, total };
    }

    [HttpPost("/manage/permission/role/{id:int}")]
    [RequiresPermissions("upms:permission:read")]
    [ApiOperation("角色权限列表")]
    public async Task<object> Role(int id) => await _service.GetTreeByRoleIdAsync(id);

    [HttpPost("/manage/permission/user/{id:int}")]
    [RequiresPermissions("upms:permission:read")]
    [ApiOperation("用户权限列表")]
    public async Task<object> UserPermissions(int id)
    {
        var typeParam = await FormValueAsync("type");
        sbyte type = 0;
        if (!string.IsNullOrWhiteSpace(typeParam)) sbyte.TryParse(typeParam, out type);
        return await _service.GetTreeByUserIdAsync(id, type);
    }

    [HttpGet("/manage/permission/create")]
    [RequiresPermissions("upms:permission:create")]
    [ApiOperation("新增权限")]
    public IActionResult CreateGet() => Spa();

    [HttpPost("/manage/permission/create")]
    [RequiresPermissions("upms:permission:create")]
    [ApiOperation("新增权限")]
    public async Task<object> Create(UpmsPermission entity)
    {
        var validator = new Validator().Length(entity.Name, 1, 20, "名称");
        if (!validator.IsSuccess) return new UpmsResult(UpmsResultConstant.INVALID_LENGTH, validator.Errors);
        var time = NowMs();
        entity.Ctime = time;
        entity.Orders = time;
        return new UpmsResult(UpmsResultConstant.SUCCESS, await _service.InsertSelectiveAsync(entity));
    }

    [HttpGet("/manage/permission/delete/{ids}")]
    [RequiresPermissions("upms:permission:delete")]
    [ApiOperation("删除权限")]
    public async Task<object> Delete(string ids)
        => new UpmsResult(UpmsResultConstant.SUCCESS, await _service.DeleteByPrimaryKeysAsync(ids));

    [HttpGet("/manage/permission/update/{id:int}")]
    [RequiresPermissions("upms:permission:update")]
    [ApiOperation("修改权限")]
    public IActionResult UpdateGet(int id) => Spa();

    [HttpPost("/manage/permission/update/{id:int}")]
    [RequiresPermissions("upms:permission:update")]
    [ApiOperation("修改权限")]
    public async Task<object> Update(int id, UpmsPermission entity)
    {
        var validator = new Validator().Length(entity.Name, 1, 20, "名称");
        if (!validator.IsSuccess) return new UpmsResult(UpmsResultConstant.INVALID_LENGTH, validator.Errors);
        entity.PermissionId = id;
        return new UpmsResult(UpmsResultConstant.SUCCESS, await _service.UpdateByPrimaryKeySelectiveAsync(entity));
    }
}

[Authorize]
public class UpmsSystemController : UpmsManageBaseController
{
    private readonly UpmsSystemService _service;
    public UpmsSystemController(UpmsSystemService service) => _service = service;

    [HttpGet("/manage/system/index")]
    [RequiresPermissions("upms:system:read")]
    [ApiOperation("系统首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/system/list")]
    [RequiresPermissions("upms:system:read")]
    [ApiOperation("系统列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string search = "", string sort = null, string order = null)
    {
        if (!IsBlank(search))
        {
            var rows = await _service.SelectByOffsetAsync(offset, limit, s => s.Title.Contains(search), sort, order);
            var total = await _service.CountAsync(s => s.Title.Contains(search));
            return new { rows, total };
        }
        return new { rows = await _service.SelectByOffsetAsync(offset, limit, null, sort, order), total = await _service.CountAsync() };
    }

    [HttpGet("/manage/system/create")]
    [RequiresPermissions("upms:system:create")]
    [ApiOperation("新增系统")]
    public IActionResult CreateGet() => Spa();

    [HttpPost("/manage/system/create")]
    [RequiresPermissions("upms:system:create")]
    [ApiOperation("新增系统")]
    public async Task<object> Create(UpmsSystem entity)
    {
        var validator = new Validator().Length(entity.Name, 1, 20, "名称").Length(entity.Title, 1, 20, "标题");
        if (!validator.IsSuccess) return new UpmsResult(UpmsResultConstant.INVALID_LENGTH, validator.Errors);
        var time = NowMs();
        entity.Ctime = time;
        entity.Orders = time;
        return new UpmsResult(UpmsResultConstant.SUCCESS, await _service.InsertSelectiveAsync(entity));
    }

    [HttpGet("/manage/system/delete/{ids}")]
    [RequiresPermissions("upms:system:delete")]
    [ApiOperation("删除系统")]
    public async Task<object> Delete(string ids)
        => new UpmsResult(UpmsResultConstant.SUCCESS, await _service.DeleteByPrimaryKeysAsync(ids));

    [HttpGet("/manage/system/update/{id:int}")]
    [RequiresPermissions("upms:system:update")]
    [ApiOperation("修改系统")]
    public IActionResult UpdateGet(int id) => Spa();

    [HttpPost("/manage/system/update/{id:int}")]
    [RequiresPermissions("upms:system:update")]
    [ApiOperation("修改系统")]
    public async Task<object> Update(int id, UpmsSystem entity)
    {
        var validator = new Validator().Length(entity.Name, 1, 20, "名称").Length(entity.Title, 1, 20, "标题");
        if (!validator.IsSuccess) return new UpmsResult(UpmsResultConstant.INVALID_LENGTH, validator.Errors);
        entity.SystemId = id;
        return new UpmsResult(UpmsResultConstant.SUCCESS, await _service.UpdateByPrimaryKeySelectiveAsync(entity));
    }
}

[Authorize]
public class UpmsLogController : UpmsManageBaseController
{
    private readonly UpmsLogService _service;
    public UpmsLogController(UpmsLogService service) => _service = service;

    [HttpGet("/manage/log/index")]
    [RequiresPermissions("upms:log:read")]
    [ApiOperation("日志首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/log/list")]
    [RequiresPermissions("upms:log:read")]
    [ApiOperation("日志列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string search = "", string sort = null, string order = null)
    {
        if (!IsBlank(search))
        {
            var rows = await _service.SelectByOffsetAsync(offset, limit, l => l.Description.Contains(search), sort, order);
            var total = await _service.CountAsync(l => l.Description.Contains(search));
            return new { rows, total };
        }
        return new { rows = await _service.SelectByOffsetAsync(offset, limit, null, sort, order), total = await _service.CountAsync() };
    }

    [HttpGet("/manage/log/delete/{ids}")]
    [RequiresPermissions("upms:log:delete")]
    [ApiOperation("删除日志")]
    public async Task<object> Delete(string ids)
        => new UpmsResult(UpmsResultConstant.SUCCESS, await _service.DeleteByPrimaryKeysAsync(ids));
}

[Authorize]
public class UpmsSessionController : UpmsManageBaseController
{
    private readonly IUpmsSessionStore _sessionStore;
    public UpmsSessionController(IUpmsSessionStore sessionStore) => _sessionStore = sessionStore;

    [HttpGet("/manage/session/index")]
    [RequiresPermissions("upms:session:read")]
    [ApiOperation("会话首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/session/list")]
    [RequiresPermissions("upms:session:read")]
    [ApiOperation("会话列表")]
    public object List(int offset = 0, int limit = 10)
    {
        var (total, rows) = _sessionStore.GetActiveSessions(offset, limit);
        return new { total, rows };
    }

    [HttpGet("/manage/session/forceout/{ids}")]
    [RequiresPermissions("upms:session:forceout")]
    [ApiOperation("强制退出")]
    public object Forceout(string ids)
    {
        var count = _sessionStore.Forceout(ids);
        return new UpmsResult(UpmsResultConstant.SUCCESS, count);
    }
}
