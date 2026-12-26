using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Zheng.Cms;
using Zheng.Common;
using Zheng.Data;
using Zheng.Data.Entities;
using Xunit;

namespace Zheng.Tests;

public class CmsServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ZhengDbContext _db;

    public CmsServiceTests()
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

    [Fact]
    public async Task BatchDelete_Removes_Multiple_Records_By_CommaSeparated_Ids()
    {
        _db.CmsTags.AddRange(
            new CmsTag { Name = "标签A", Alias = "tag-a" },
            new CmsTag { Name = "标签B", Alias = "tag-b" });
        await _db.SaveChangesAsync();
        var ids = string.Join(",", _db.CmsTags.Select(t => t.TagId).ToList());
        var service = new CmsTagService(_db);

        var count = await service.DeleteByPrimaryKeysAsync(ids);

        Assert.Equal(2, count);
        Assert.Equal(0, await service.CountAsync());
    }

    [Fact]
    public async Task Menu_UpDown_SwapsAdjacentSiblingOrders()
    {
        var top1 = new CmsMenu { Pid = null, Name = "首页", Url = "/", Orders = 1 };
        var top2 = new CmsMenu { Pid = null, Name = "博客", Url = "/blog", Orders = 2 };
        var top3 = new CmsMenu { Pid = null, Name = "资讯", Url = "/news", Orders = 3 };
        _db.CmsMenus.AddRange(top1, top2, top3);
        // 子菜单与顶层菜单 orders 独立，不应互相影响
        var child1 = new CmsMenu { Pid = 1, Name = "子菜单A", Url = "/a", Orders = 1 };
        var child2 = new CmsMenu { Pid = 1, Name = "子菜单B", Url = "/b", Orders = 2 };
        _db.CmsMenus.AddRange(child1, child2);
        await _db.SaveChangesAsync();

        var service = new CmsMenuService(_db);

        // 顶层：top2 上移 -> 与 top1 交换 orders
        var moved = await service.UpAsync(top2.MenuId);
        Assert.NotNull(moved);
        var rows = await service.SelectListAsync(m => m.Pid == null);
        Assert.Equal(2, rows.Single(m => m.MenuId == top1.MenuId).Orders);
        Assert.Equal(1, rows.Single(m => m.MenuId == top2.MenuId).Orders);
        Assert.Equal(3, rows.Single(m => m.MenuId == top3.MenuId).Orders);
        // 子菜单不受影响
        var children = await service.SelectListAsync(m => m.Pid == 1);
        Assert.Equal(1, children.Single(m => m.MenuId == child1.MenuId).Orders);
        Assert.Equal(2, children.Single(m => m.MenuId == child2.MenuId).Orders);

        // 顶层：top1 位于首位，不能再上移
        Assert.Null(await service.UpAsync(top2.MenuId));

        // 顶层：top2 下移 -> 与 top3 交换
        Assert.NotNull(await service.DownAsync(top2.MenuId));
        rows = await service.SelectListAsync(m => m.Pid == null);
        Assert.Equal(2, rows.Single(m => m.MenuId == top2.MenuId).Orders);
        Assert.Equal(3, rows.Single(m => m.MenuId == top3.MenuId).Orders);
        Assert.Equal(1, rows.Single(m => m.MenuId == top1.MenuId).Orders);

        // 末尾菜单不能再下移；不存在的菜单返回 null
        Assert.Null(await service.DownAsync(top3.MenuId));
        Assert.Null(await service.UpAsync(999999));
    }

    [Fact]
    public async Task Article_Query_ByTitleStatus_WithPagingAndSort()
    {
        _db.CmsArticles.AddRange(
            new CmsArticle { Title = "java开发笔记", Status = 1, SystemId = 3, Ctime = 100, Orders = 1 },
            new CmsArticle { Title = "java进阶", Status = 1, SystemId = 3, Ctime = 300, Orders = 3 },
            new CmsArticle { Title = "java草稿", Status = 0, SystemId = 3, Ctime = 200, Orders = 2 },
            new CmsArticle { Title = "python笔记", Status = 1, SystemId = 3, Ctime = 400, Orders = 4 });
        await _db.SaveChangesAsync();

        var service = new CmsArticleService(_db);
        var total = await service.CountAsync(a => a.Title.Contains("java") && a.Status == 1);
        Assert.Equal(2, total);

        var page = await service.SelectByOffsetAsync(0, 1, a => a.Title.Contains("java") && a.Status == 1, "ctime", "desc");
        Assert.Single(page);
        Assert.Equal("java进阶", page[0].Title);

        var all = await service.SelectListAsync(a => a.Status == 1, "ctime", "desc");
        Assert.Equal(3, all.Count);
        Assert.Equal("python笔记", all[0].Title);
    }
}
