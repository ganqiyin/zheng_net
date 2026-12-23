using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Zheng.Common;
using Zheng.Data;
using Zheng.Data.Entities;

namespace Zheng.Upms;

public class PermissionCheckDto
{
    public int Id { get; set; }
    public bool Checked { get; set; }
    public sbyte? Type { get; set; }
}

public enum LoginStatus
{
    Success,
    EmptyUsername,
    EmptyPassword,
    InvalidUsername,
    InvalidPassword,
    LockedAccount
}

/// <summary>对应 com.zheng.upms.rpc.api.UpmsApiService 及 UpmsApiServiceImpl</summary>
public class UpmsApiService
{
    private readonly ZhengDbContext _db;

    public UpmsApiService(ZhengDbContext db)
    {
        _db = db;
    }

    public virtual async Task<UpmsUser> SelectUpmsUserByUsernameAsync(string username)
    {
        if (string.IsNullOrEmpty(username)) return null;
        return await _db.UpmsUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Username == username);
    }

    public virtual async Task<bool> CheckPasswordAsync(UpmsUser user, string password)
    {
        if (user == null) return false;
        var hash = MD5Util.md5((password ?? "") + (user.Salt ?? ""));
        return string.Equals(hash, user.Password, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>认证（对应 UpmsRealm.doGetAuthenticationInfo）</summary>
    public virtual async Task<LoginStatus> AuthenticateAsync(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username)) return LoginStatus.EmptyUsername;
        if (string.IsNullOrWhiteSpace(password)) return LoginStatus.EmptyPassword;
        var user = await SelectUpmsUserByUsernameAsync(username);
        if (user == null) return LoginStatus.InvalidUsername;
        if (!await CheckPasswordAsync(user, password)) return LoginStatus.InvalidPassword;
        if (user.Locked == 1) return LoginStatus.LockedAccount;
        return LoginStatus.Success;
    }

    /// <summary>根据用户id获取所拥有的权限（角色权限 ∪ 用户增权限 - 用户减权限）</summary>
    public virtual async Task<List<UpmsPermission>> SelectUpmsPermissionByUpmsUserIdAsync(int userId)
    {
        var user = await _db.UpmsUsers.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == userId);
        if (user == null || user.Locked == 1) return null;

        var roleIds = await _db.UpmsUserRoles.AsNoTracking()
            .Where(ur => ur.UserId == userId && ur.RoleId != null)
            .Select(ur => ur.RoleId!.Value)
            .ToListAsync();
        var rolePermissionIds = await _db.UpmsRolePermissions.AsNoTracking()
            .Where(rp => roleIds.Contains(rp.RoleId))
            .Select(rp => rp.PermissionId)
            .ToListAsync();
        var addIds = await _db.UpmsUserPermissions.AsNoTracking()
            .Where(up => up.UserId == userId && up.Type == 1)
            .Select(up => up.PermissionId)
            .ToListAsync();
        var excludeIds = await _db.UpmsUserPermissions.AsNoTracking()
            .Where(up => up.UserId == userId && up.Type == -1)
            .Select(up => up.PermissionId)
            .ToListAsync();

        var allowed = rolePermissionIds.Union(addIds).Except(excludeIds).Distinct().ToList();
        return await _db.UpmsPermissions.AsNoTracking()
            .Where(p => p.Status == 1 && allowed.Contains(p.PermissionId))
            .OrderBy(p => p.Orders)
            .ToListAsync();
    }

    public virtual async Task<List<UpmsPermission>> SelectUpmsPermissionByUpmsUserIdByCacheAsync(int userId)
        => await SelectUpmsPermissionByUpmsUserIdAsync(userId);

    public virtual async Task<List<UpmsRole>> SelectUpmsRoleByUpmsUserIdAsync(int userId)
    {
        var user = await _db.UpmsUsers.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == userId);
        if (user == null || user.Locked == 1) return null;
        var roleIds = await _db.UpmsUserRoles.AsNoTracking()
            .Where(ur => ur.UserId == userId && ur.RoleId != null)
            .Select(ur => ur.RoleId!.Value)
            .ToListAsync();
        return await _db.UpmsRoles.AsNoTracking()
            .Where(r => roleIds.Contains(r.RoleId))
            .ToListAsync();
    }

    public virtual async Task<List<UpmsRole>> SelectUpmsRoleByUpmsUserIdByCacheAsync(int userId)
        => await SelectUpmsRoleByUpmsUserIdAsync(userId);

    public virtual async Task<List<UpmsRolePermission>> SelectUpmsRolePermisstionByUpmsRoleIdAsync(int roleId)
        => await _db.UpmsRolePermissions.AsNoTracking().Where(rp => rp.RoleId == roleId).ToListAsync();

    public virtual async Task<List<UpmsUserPermission>> SelectUpmsUserPermissionByUpmsUserIdAsync(int userId)
        => await _db.UpmsUserPermissions.AsNoTracking().Where(up => up.UserId == userId).ToListAsync();

    public virtual async Task<List<UpmsSystem>> SelectUpmsSystemByStatusAsync(byte status)
        => await _db.UpmsSystems.AsNoTracking().Where(s => s.Status == status).OrderBy(s => s.Orders).ToListAsync();

    public virtual async Task<List<UpmsOrganization>> SelectAllOrganizationsAsync()
        => await _db.UpmsOrganizations.AsNoTracking().ToListAsync();

    public virtual async Task<int> InsertUpmsLogSelectiveAsync(UpmsLog record)
    {
        _db.UpmsLogs.Add(record);
        return await _db.SaveChangesAsync();
    }

    public virtual async Task<List<string>> GetPermissionsByUsernameAsync(string username)
    {
        var user = await SelectUpmsUserByUsernameAsync(username);
        if (user == null) return new List<string>();
        var permissions = await SelectUpmsPermissionByUpmsUserIdAsync(user.UserId);
        return permissions == null
            ? new List<string>()
            : permissions.Where(p => !string.IsNullOrWhiteSpace(p.PermissionValue))
                .Select(p => p.PermissionValue).Distinct().ToList();
    }
}

/// <summary>对应 UpmsUserService</summary>
public class UpmsUserService : BaseService<UpmsUser>
{
    public UpmsUserService(ZhengDbContext db) : base(db)
    {
    }

    /// <summary>创建用户；帐号已存在返回 null</summary>
    public virtual async Task<UpmsUser> CreateUserAsync(UpmsUser user)
    {
        var exists = await Db.UpmsUsers.AnyAsync(u => u.Username == user.Username);
        if (exists) return null;
        Db.UpmsUsers.Add(user);
        await Db.SaveChangesAsync();
        return user;
    }
}

public class UpmsRoleService : BaseService<UpmsRole>
{
    public UpmsRoleService(ZhengDbContext db) : base(db)
    {
    }
}

public class UpmsSystemService : BaseService<UpmsSystem>
{
    public UpmsSystemService(ZhengDbContext db) : base(db)
    {
    }

    public virtual async Task<UpmsSystem> SelectUpmsSystemByNameAsync(string name)
        => await Set.AsNoTracking().FirstOrDefaultAsync(s => s.Name == name);
}

public class UpmsOrganizationService : BaseService<UpmsOrganization>
{
    public UpmsOrganizationService(ZhengDbContext db) : base(db)
    {
    }
}

public class UpmsLogService : BaseService<UpmsLog>
{
    public UpmsLogService(ZhengDbContext db) : base(db)
    {
    }
}

/// <summary>对应 UpmsUserRoleService.role(String[] roleIds, int id)</summary>
public class UpmsUserRoleService : BaseService<UpmsUserRole>
{
    public UpmsUserRoleService(ZhengDbContext db) : base(db)
    {
    }

    public virtual async Task<int> RoleAsync(string[] roleIds, int id)
    {
        var result = 0;
        var old = await Db.UpmsUserRoles.Where(r => r.UserId == id).ToListAsync();
        Db.UpmsUserRoles.RemoveRange(old);
        await Db.SaveChangesAsync();
        if (roleIds != null)
        {
            foreach (var roleId in roleIds)
            {
                if (string.IsNullOrWhiteSpace(roleId)) continue;
                if (!int.TryParse(roleId, out var parsed)) continue;
                var entity = new UpmsUserRole { UserId = id, RoleId = parsed };
                Db.UpmsUserRoles.Add(entity);
                await Db.SaveChangesAsync();
                result = 1;
            }
        }
        return result;
    }
}

/// <summary>对应 UpmsUserOrganizationService.organization(String[] organizationIds, int id)</summary>
public class UpmsUserOrganizationService : BaseService<UpmsUserOrganization>
{
    public UpmsUserOrganizationService(ZhengDbContext db) : base(db)
    {
    }

    public virtual async Task<int> OrganizationAsync(string[] organizationIds, int id)
    {
        var result = 0;
        var old = await Db.UpmsUserOrganizations.Where(o => o.UserId == id).ToListAsync();
        Db.UpmsUserOrganizations.RemoveRange(old);
        await Db.SaveChangesAsync();
        if (organizationIds != null)
        {
            foreach (var orgId in organizationIds)
            {
                if (string.IsNullOrWhiteSpace(orgId)) continue;
                if (!int.TryParse(orgId, out var parsed)) continue;
                Db.UpmsUserOrganizations.Add(new UpmsUserOrganization { UserId = id, OrganizationId = parsed });
                await Db.SaveChangesAsync();
                result = 1;
            }
        }
        return result;
    }
}

/// <summary>对应 UpmsRolePermissionService.rolePermission(JSONArray datas, int id)</summary>
public class UpmsRolePermissionService : BaseService<UpmsRolePermission>
{
    public UpmsRolePermissionService(ZhengDbContext db) : base(db)
    {
    }

    public virtual async Task<int> RolePermissionAsync(List<PermissionCheckDto> datas, int id)
    {
        if (datas == null) return 0;
        var deleteIds = new List<int>();
        foreach (var item in datas)
        {
            if (!item.Checked)
            {
                deleteIds.Add(item.Id);
            }
            else
            {
                var exists = await Db.UpmsRolePermissions.AnyAsync(rp => rp.RoleId == id && rp.PermissionId == item.Id);
                if (!exists)
                {
                    Db.UpmsRolePermissions.Add(new UpmsRolePermission { RoleId = id, PermissionId = item.Id });
                    await Db.SaveChangesAsync();
                }
            }
        }
        if (deleteIds.Count > 0)
        {
            var toDelete = await Db.UpmsRolePermissions
                .Where(rp => rp.RoleId == id && deleteIds.Contains(rp.PermissionId)).ToListAsync();
            Db.UpmsRolePermissions.RemoveRange(toDelete);
            await Db.SaveChangesAsync();
        }
        return datas.Count;
    }
}

/// <summary>对应 UpmsUserPermissionService.permission(JSONArray datas, int id)</summary>
public class UpmsUserPermissionService : BaseService<UpmsUserPermission>
{
    public UpmsUserPermissionService(ZhengDbContext db) : base(db)
    {
    }

    public virtual async Task<int> PermissionAsync(List<PermissionCheckDto> datas, int id)
    {
        if (datas == null) return 0;
        foreach (var item in datas)
        {
            var type = item.Type ?? 0;
            if (item.Checked)
            {
                var exists = await Db.UpmsUserPermissions.AnyAsync(up =>
                    up.UserId == id && up.PermissionId == item.Id && up.Type == type);
                if (!exists)
                {
                    Db.UpmsUserPermissions.Add(new UpmsUserPermission
                    {
                        UserId = id,
                        PermissionId = item.Id,
                        Type = type
                    });
                    await Db.SaveChangesAsync();
                }
            }
            else
            {
                // 镜像原逻辑：删除该权限+类型的记录
                var toDelete = await Db.UpmsUserPermissions.AnyAsync(up =>
                    up.PermissionId == item.Id && up.Type == type)
                    ? await Db.UpmsUserPermissions.Where(up => up.PermissionId == item.Id && up.Type == type).ToListAsync()
                    : new List<UpmsUserPermission>();
                if (toDelete.Count > 0)
                {
                    Db.UpmsUserPermissions.RemoveRange(toDelete);
                    await Db.SaveChangesAsync();
                }
            }
        }
        return datas.Count;
    }
}

/// <summary>对应 UpmsPermissionService：权限树</summary>
public class UpmsPermissionService : BaseService<UpmsPermission>
{
    public UpmsPermissionService(ZhengDbContext db) : base(db)
    {
    }

    public class TreeNode
    {
        public int id { get; set; }
        public string name { get; set; }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? nocheck { get; set; }

        public bool open { get; set; }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? @checked { get; set; }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public List<TreeNode> children { get; set; }
    }

    private static List<TreeNode> BuildTree(List<UpmsSystem> systems, List<UpmsPermission> permissions, HashSet<int> checkedIds, bool withNoCheck)
    {
        var result = new List<TreeNode>();
        foreach (var system in systems)
        {
            var sysNode = new TreeNode { id = system.SystemId, name = system.Title, open = true, nocheck = withNoCheck ? true : null };
            var sysPerms = permissions.Where(p => p.SystemId == system.SystemId).ToList();
            if (sysPerms.Count == 0)
            {
                result.Add(sysNode);
                continue;
            }
            var folders = new List<TreeNode>();
            foreach (var folder in sysPerms.Where(p => (p.Pid ?? 0) == 0 && p.Type == 1))
            {
                var folderNode = new TreeNode
                {
                    id = folder.PermissionId, name = folder.Name, open = true,
                    @checked = checkedIds != null && checkedIds.Contains(folder.PermissionId) ? true : null
                };
                var menus = new List<TreeNode>();
                foreach (var menu in sysPerms.Where(p => p.Pid == folder.PermissionId && p.Type == 2))
                {
                    var menuNode = new TreeNode
                    {
                        id = menu.PermissionId, name = menu.Name, open = true,
                        @checked = checkedIds != null && checkedIds.Contains(menu.PermissionId) ? true : null
                    };
                    var buttons = new List<TreeNode>();
                    foreach (var button in sysPerms.Where(p => p.Pid == menu.PermissionId && p.Type == 3))
                    {
                        buttons.Add(new TreeNode
                        {
                            id = button.PermissionId, name = button.Name, open = true,
                            @checked = checkedIds != null && checkedIds.Contains(button.PermissionId) ? true : null
                        });
                    }
                    if (buttons.Count > 0) menuNode.children = buttons;
                    menus.Add(menuNode);
                }
                if (menus.Count > 0) folderNode.children = menus;
                folders.Add(folderNode);
            }
            if (folders.Count > 0) sysNode.children = folders;
            result.Add(sysNode);
        }
        return result;
    }

    public virtual async Task<List<TreeNode>> GetTreeByRoleIdAsync(int roleId)
    {
        var rolePermissions = await Db.UpmsRolePermissions.AsNoTracking().Where(rp => rp.RoleId == roleId).ToListAsync();
        var checkedIds = rolePermissions.Select(rp => rp.PermissionId).ToHashSet();
        var systems = await Db.UpmsSystems.AsNoTracking().Where(s => s.Status == 1).OrderBy(s => s.Orders).ToListAsync();
        var permissions = await Db.UpmsPermissions.AsNoTracking().Where(p => p.Status == 1).OrderBy(p => p.Orders).ToListAsync();
        return BuildTree(systems, permissions, checkedIds, true);
    }

    public virtual async Task<List<TreeNode>> GetTreeByUserIdAsync(int userId, sbyte type)
    {
        var userPermissions = await Db.UpmsUserPermissions.AsNoTracking()
            .Where(up => up.UserId == userId && up.Type == type).ToListAsync();
        var checkedIds = userPermissions.Select(up => up.PermissionId).ToHashSet();
        var systems = await Db.UpmsSystems.AsNoTracking().Where(s => s.Status == 1).OrderBy(s => s.Orders).ToListAsync();
        var permissions = await Db.UpmsPermissions.AsNoTracking().Where(p => p.Status == 1).OrderBy(p => p.Orders).ToListAsync();
        return BuildTree(systems, permissions, checkedIds, true);
    }
}
