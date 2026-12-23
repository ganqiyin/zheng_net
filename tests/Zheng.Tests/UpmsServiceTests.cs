using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Zheng.Common;
using Zheng.Data;
using Zheng.Data.Entities;
using Zheng.Upms;

namespace Zheng.Tests;

public class UpmsServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ZhengDbContext _db;

    public UpmsServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<ZhengDbContext>()
            .UseSqlite(_connection)
            .Options;
        _db = new ZhengDbContext(options);
        _db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private (UpmsUser user, UpmsRole role, UpmsPermission folder, UpmsPermission menu, UpmsPermission button, UpmsPermission button2)
        SeedRbac()
    {
        var user = new UpmsUser
        {
            Username = "tester",
            Salt = "salt1",
            Password = MD5Util.md5("pass1" + "salt1"),
            Realname = "测试用户",
            Locked = 0,
            Ctime = 1
        };
        _db.UpmsUsers.Add(user);
        var locked = new UpmsUser
        {
            Username = "locked",
            Salt = "salt2",
            Password = MD5Util.md5("pass2" + "salt2"),
            Realname = "锁定用户",
            Locked = 1,
            Ctime = 1
        };
        _db.UpmsUsers.Add(locked);

        var system = new UpmsSystem { Name = "upms", Title = "权限系统", Status = 1, Orders = 1, Ctime = 1 };
        _db.UpmsSystems.Add(system);
        var role = new UpmsRole { Name = "admin", Title = "管理员", Ctime = 1, Orders = 1 };
        _db.UpmsRoles.Add(role);
        _db.SaveChanges();

        var folder = new UpmsPermission
        {
            SystemId = system.SystemId, Pid = 0, Name = "用户管理", Type = 1, Icon = "user",
            Status = 1, Ctime = 1, Orders = 1
        };
        _db.UpmsPermissions.Add(folder);
        _db.SaveChanges();

        var menu = new UpmsPermission
        {
            SystemId = system.SystemId, Pid = folder.PermissionId, Name = "用户列表", Type = 2,
            PermissionValue = "upms:user:read", Uri = "/manage/user/index", Status = 1, Ctime = 1, Orders = 2
        };
        _db.UpmsPermissions.Add(menu);
        _db.SaveChanges();

        var button = new UpmsPermission
        {
            SystemId = system.SystemId, Pid = menu.PermissionId, Name = "新增用户", Type = 3,
            PermissionValue = "upms:user:create", Status = 1, Ctime = 1, Orders = 3
        };
        var button2 = new UpmsPermission
        {
            SystemId = system.SystemId, Pid = menu.PermissionId, Name = "删除用户", Type = 3,
            PermissionValue = "upms:user:delete", Status = 1, Ctime = 1, Orders = 4
        };
        _db.UpmsPermissions.AddRange(button, button2);
        _db.SaveChanges();

        _db.UpmsUserRoles.Add(new UpmsUserRole { UserId = user.UserId, RoleId = role.RoleId });
        _db.UpmsRolePermissions.AddRange(
            new UpmsRolePermission { RoleId = role.RoleId, PermissionId = menu.PermissionId },
            new UpmsRolePermission { RoleId = role.RoleId, PermissionId = button.PermissionId },
            new UpmsRolePermission { RoleId = role.RoleId, PermissionId = button2.PermissionId });
        // 用户排除「新增用户」权限
        _db.UpmsUserPermissions.Add(new UpmsUserPermission
        {
            UserId = user.UserId, PermissionId = button.PermissionId, Type = -1
        });
        _db.SaveChanges();

        return (user, role, folder, menu, button, button2);
    }

    [Fact]
    public async Task Authenticate_ReturnsExpectedStatuses()
    {
        SeedRbac();
        var api = new UpmsApiService(_db);

        Assert.Equal(LoginStatus.EmptyUsername, await api.AuthenticateAsync("", "pass1"));
        Assert.Equal(LoginStatus.EmptyPassword, await api.AuthenticateAsync("tester", ""));
        Assert.Equal(LoginStatus.InvalidUsername, await api.AuthenticateAsync("nobody", "pass1"));
        Assert.Equal(LoginStatus.InvalidPassword, await api.AuthenticateAsync("tester", "wrong"));
        Assert.Equal(LoginStatus.Success, await api.AuthenticateAsync("tester", "pass1"));
        Assert.Equal(LoginStatus.LockedAccount, await api.AuthenticateAsync("locked", "pass2"));
    }

    [Fact]
    public async Task Permissions_UnionRoleAndAdd_MinusExcluded()
    {
        var seed = SeedRbac();
        var api = new UpmsApiService(_db);

        var permissions = await api.SelectUpmsPermissionByUpmsUserIdAsync(seed.user.UserId);
        Assert.NotNull(permissions);
        // 角色权限 M/B/B2，排除 B（新增用户）后仅剩 M 与 B2
        Assert.Equal(new[] { "upms:user:read", "upms:user:delete" },
            permissions.Select(p => p.PermissionValue).ToArray());

        var values = await api.GetPermissionsByUsernameAsync("tester");
        Assert.Contains("upms:user:read", values);
        Assert.DoesNotContain("upms:user:create", values);

        var roles = await api.SelectUpmsRoleByUpmsUserIdAsync(seed.user.UserId);
        Assert.Single(roles);
        Assert.Equal("admin", roles[0].Name);
    }

    [Fact]
    public async Task PermissionTree_ByRole_And_ByUser()
    {
        var seed = SeedRbac();
        var service = new UpmsPermissionService(_db);

        var roleTree = await service.GetTreeByRoleIdAsync(seed.role.RoleId);
        var systemNode = Assert.Single(roleTree);
        Assert.True(systemNode.nocheck);
        var folderNode = Assert.Single(systemNode.children);
        Assert.Equal(seed.folder.PermissionId, folderNode.id);
        var menuNode = Assert.Single(folderNode.children);
        Assert.True(menuNode.@checked);
        Assert.Equal(2, menuNode.children.Count);
        Assert.All(menuNode.children, b => Assert.True(b.@checked));

        var userTree = await service.GetTreeByUserIdAsync(seed.user.UserId, -1);
        var userButton = userTree[0].children[0].children[0].children
            .Single(b => b.id == seed.button.PermissionId);
        Assert.True(userButton.@checked);
    }

    [Fact]
    public async Task UserPermission_DeleteOnlyAffectsTargetUser()
    {
        var seed = SeedRbac();
        var other = new UpmsUser
        {
            Username = "other", Salt = "s", Password = MD5Util.md5("p" + "s"),
            Realname = "其他用户", Locked = 0, Ctime = 1
        };
        _db.UpmsUsers.Add(other);
        _db.SaveChanges();
        _db.UpmsUserPermissions.Add(new UpmsUserPermission
        {
            UserId = other.UserId, PermissionId = seed.button.PermissionId, Type = -1
        });
        _db.SaveChanges();

        var service = new UpmsUserPermissionService(_db);
        await service.PermissionAsync(new List<PermissionCheckDto>
        {
            new() { Id = seed.button.PermissionId, Checked = false, Type = -1 }
        }, seed.user.UserId);

        Assert.False(await _db.UpmsUserPermissions.AnyAsync(p =>
            p.UserId == seed.user.UserId && p.PermissionId == seed.button.PermissionId && p.Type == -1));
        Assert.True(await _db.UpmsUserPermissions.AnyAsync(p =>
            p.UserId == other.UserId && p.PermissionId == seed.button.PermissionId && p.Type == -1));
    }
}
