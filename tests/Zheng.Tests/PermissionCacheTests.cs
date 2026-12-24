using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Zheng.Data;
using Zheng.Data.Entities;
using StackExchange.Redis;
using Zheng.Upms;
using Xunit;

namespace Zheng.Tests;

public class PermissionCacheTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ZhengDbContext _db;

    public PermissionCacheTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<ZhengDbContext>().UseSqlite(_connection).Options;
        _db = new ZhengDbContext(options);
        _db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private (UpmsUser user, UpmsRole role, UpmsPermission p1, UpmsPermission p2) Seed()
    {
        var user = new UpmsUser { Username = "cacheuser", Salt = "s", Password = "p", Realname = "缓存用户", Locked = 0, Ctime = 1 };
        _db.UpmsUsers.Add(user);
        _db.SaveChanges();

        var role = new UpmsRole { Name = "cacherole", Title = "缓存角色", Ctime = 1, Orders = 1 };
        _db.UpmsRoles.Add(role);
        _db.SaveChanges();

        var system = new UpmsSystem { Name = "sys", Title = "系统", Status = 1, Orders = 1, Ctime = 1 };
        _db.UpmsSystems.Add(system);
        _db.SaveChanges();

        var p1 = new UpmsPermission { SystemId = system.SystemId, Pid = 0, Name = "读", Type = 2, PermissionValue = "cache:read", Status = 1, Ctime = 1, Orders = 1 };
        var p2 = new UpmsPermission { SystemId = system.SystemId, Pid = 0, Name = "写", Type = 2, PermissionValue = "cache:write", Status = 1, Ctime = 1, Orders = 2 };
        _db.UpmsPermissions.AddRange(p1, p2);
        _db.SaveChanges();

        _db.UpmsUserRoles.Add(new UpmsUserRole { UserId = user.UserId, RoleId = role.RoleId });
        _db.UpmsRolePermissions.Add(new UpmsRolePermission { RoleId = role.RoleId, PermissionId = p1.PermissionId });
        _db.SaveChanges();
        return (user, role, p1, p2);
    }

    [Fact]
    public async Task Cache_Hit_And_Invalidated_By_UserPermission_And_UserRole_Changes()
    {
        var seed = Seed();
        var cache = new UpmsPermissionCache(60);
        var api = new UpmsApiService(_db, cache);

        var first = await api.GetPermissionsByUsernameAsync("cacheuser");
        Assert.Equal(new[] { "cache:read" }, first);
        Assert.True(cache.Count > 0);

        // 直接改库但不清缓存：仍返回缓存值
        _db.UpmsUserPermissions.Add(new UpmsUserPermission
        {
            UserId = seed.user.UserId, PermissionId = seed.p2.PermissionId, Type = 1
        });
        await _db.SaveChangesAsync();
        var cached = await api.GetPermissionsByUsernameAsync("cacheuser");
        Assert.Equal(new[] { "cache:read" }, cached);

        // 通过用户权限服务写入会清缓存，下次读取得到最新权限
        var userPermissionService = new UpmsUserPermissionService(_db, cache);
        await userPermissionService.PermissionAsync(new List<PermissionCheckDto>
        {
            new() { Id = seed.p2.PermissionId, Checked = true, Type = 1 }
        }, seed.user.UserId);
        Assert.Equal(0, cache.Count);
        var updated = await api.GetPermissionsByUsernameAsync("cacheuser");
        Assert.Equal(new[] { "cache:read", "cache:write" }, updated.OrderBy(v => v).ToArray());

        // 角色缓存：直接解除用户角色后仍命中缓存；通过 UserRoleService 变更后缓存失效
        var rolesCached = await api.SelectUpmsRoleByUpmsUserIdByCacheAsync(seed.user.UserId);
        Assert.Single(rolesCached);
        var userRoleService = new UpmsUserRoleService(_db, cache);
        await userRoleService.RoleAsync(Array.Empty<string>(), seed.user.UserId);
        var rolesAfter = await api.SelectUpmsRoleByUpmsUserIdByCacheAsync(seed.user.UserId);
        Assert.Empty(rolesAfter);
    }

    [Fact]
    public async Task Cache_Disabled_When_Ttl_Is_Zero()
    {
        var seed = Seed();
        var cache = new UpmsPermissionCache(0);
        Assert.False(cache.Enabled);
        var api = new UpmsApiService(_db, cache);

        Assert.Equal(new[] { "cache:read" }, await api.GetPermissionsByUsernameAsync("cacheuser"));
        _db.UpmsUserPermissions.Add(new UpmsUserPermission
        {
            UserId = seed.user.UserId, PermissionId = seed.p2.PermissionId, Type = 1
        });
        await _db.SaveChangesAsync();
        var values = await api.GetPermissionsByUsernameAsync("cacheuser");
        Assert.Equal(new[] { "cache:read", "cache:write" }, values.OrderBy(v => v).ToArray());
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public async Task RolePermission_And_User_Crud_Invalidate_Cache()
    {
        var seed = Seed();
        var cache = new UpmsPermissionCache(60);
        var api = new UpmsApiService(_db, cache);
        Assert.Equal(new[] { "cache:read" }, await api.GetPermissionsByUsernameAsync("cacheuser"));

        // 角色权限增加 cache:write
        var rolePermissionService = new UpmsRolePermissionService(_db, cache);
        await rolePermissionService.RolePermissionAsync(new List<PermissionCheckDto>
        {
            new() { Id = seed.p2.PermissionId, Checked = true }
        }, seed.role.RoleId);
        var values = await api.GetPermissionsByUsernameAsync("cacheuser");
        Assert.Equal(new[] { "cache:read", "cache:write" }, values.OrderBy(v => v).ToArray());

        // 用户更新/锁定后清缓存
        await api.GetPermissionsByUsernameAsync("cacheuser");
        Assert.True(cache.Count > 0);
        var userService = new UpmsUserService(_db, cache);
        var incoming = new UpmsUser { UserId = seed.user.UserId, Locked = 1 };
        await userService.UpdateByPrimaryKeySelectiveAsync(incoming);
        var lockedValues = await api.GetPermissionsByUsernameAsync("cacheuser");
        Assert.Empty(lockedValues);
    }

    [Fact]
    public void Distributed_Redis_Cache_Shares_Entries_And_Invalidates_Across_Instances()
    {
        IConnectionMultiplexer connection;
        try
        {
            connection = ConnectionMultiplexer.Connect(new ConfigurationOptions
            {
                EndPoints = { "127.0.0.1:6379" },
                AbortOnConnectFail = true,
                ConnectTimeout = 500,
                SyncTimeout = 500
            });
        }
        catch
        {
            // 本机未运行 Redis 时跳过分布式缓存用例；内存缓存用例仍会执行
            return;
        }

        using (connection)
        {
            var prefix = "zheng:it:perm:" + Guid.NewGuid().ToString("N") + ":";
            try
            {
                var instanceA = new UpmsPermissionCache(60, connection, prefix);
                var instanceB = new UpmsPermissionCache(60, connection, prefix);
                Assert.True(instanceA.Distributed);

                instanceA.Set("perm:1", new List<string> { "a", "b" });
                Assert.True(instanceB.TryGet<List<string>>("perm:1", out var shared));
                Assert.Equal(new[] { "a", "b" }, shared);

                // B 实例清空版本号，A 实例立即读取不到旧缓存
                instanceB.Clear();
                Assert.False(instanceA.TryGet<List<string>>("perm:1", out _));

                instanceA.Set("perm:2", new List<string> { "c" });
                instanceA.Remove("perm:2");
                Assert.False(instanceA.TryGet<List<string>>("perm:2", out _));
            }
            finally
            {
                var db = connection.GetDatabase();
                foreach (var endpoint in connection.GetEndPoints())
                {
                    var server = connection.GetServer(endpoint);
                    if (!server.IsConnected) continue;
                    foreach (var key in server.Keys(pattern: prefix + "*"))
                        db.KeyDelete(key);
                }
            }
        }
    }
}
