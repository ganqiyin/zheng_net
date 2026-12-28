using Microsoft.EntityFrameworkCore;
using Zheng.Data;
using Zheng.Data.Entities;

namespace Zheng.Cms;

public class CmsArticleService : BaseService<CmsArticle>
{
    public CmsArticleService(ZhengDbContext db) : base(db) { }

    /// <summary>对应 CmsArticleExtMapper.selectCmsArticlesByCategoryId</summary>
    public virtual async Task<List<CmsArticle>> SelectCmsArticlesByCategoryIdAsync(int categoryId, int offset, int limit)
    {
        if (offset < 0) offset = 0;
        if (limit <= 0) limit = 10;
        var query = from a in Db.CmsArticles.AsNoTracking()
                    join ac in Db.CmsArticleCategories.AsNoTracking() on a.ArticleId equals ac.ArticleId
                    where a.Status == 1 && ac.CategoryId == categoryId
                    orderby a.ArticleId descending
                    select a;
        return await query.Skip(offset).Take(limit).ToListAsync();
    }

    public virtual async Task<long> CountByCategoryIdAsync(int categoryId)
    {
        var query = from a in Db.CmsArticles.AsNoTracking()
                    join ac in Db.CmsArticleCategories.AsNoTracking() on a.ArticleId equals ac.ArticleId
                    where a.Status == 1 && ac.CategoryId == categoryId
                    select a.ArticleId;
        return await query.LongCountAsync();
    }

    /// <summary>对应 CmsArticleExtMapper.selectCmsArticlesByTagId</summary>
    public virtual async Task<List<CmsArticle>> SelectCmsArticlesByTagIdAsync(int tagId, int offset, int limit)
    {
        if (offset < 0) offset = 0;
        if (limit <= 0) limit = 10;
        var query = from a in Db.CmsArticles.AsNoTracking()
                    join at in Db.CmsArticleTags.AsNoTracking() on a.ArticleId equals at.ArticleId
                    where a.Status == 1 && at.TagId == tagId
                    orderby a.ArticleId descending
                    select a;
        return await query.Skip(offset).Take(limit).ToListAsync();
    }

    public virtual async Task<long> CountByTagIdAsync(int tagId)
    {
        var query = from a in Db.CmsArticles.AsNoTracking()
                    join at in Db.CmsArticleTags.AsNoTracking() on a.ArticleId equals at.ArticleId
                    where a.Status == 1 && at.TagId == tagId
                    select a.ArticleId;
        return await query.LongCountAsync();
    }

    /// <summary>文章详情访问时原子自增阅读数（数据库侧 readnumber = readnumber + 1）</summary>
    public virtual async Task<int> IncrementReadNumberAsync(int articleId)
    {
        return await Db.CmsArticles.Where(a => a.ArticleId == articleId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Readnumber, a => a.Readnumber + 1));
    }

    /// <summary>同系统已发布文章（排除当前文章），按发布时间倒序取前 limit 篇作为相关文章</summary>
    public virtual async Task<List<CmsArticle>> SelectRelatedArticlesAsync(int articleId, int? systemId, int limit = 5)
    {
        if (!systemId.HasValue) return new List<CmsArticle>();
        if (limit <= 0) limit = 5;
        var sid = systemId.Value;
        return await Db.CmsArticles.AsNoTracking()
            .Where(a => a.Status == 1 && a.SystemId == sid && a.ArticleId != articleId)
            .OrderByDescending(a => a.Ctime).ThenByDescending(a => a.ArticleId)
            .Take(limit).ToListAsync();
    }

    /// <summary>同步文章类目关联：先清空后重建（去重）</summary>
    public virtual async Task SyncCategoriesAsync(int articleId, IEnumerable<int> categoryIds)
    {
        var existing = await Db.CmsArticleCategories.Where(ac => ac.ArticleId == articleId).ToListAsync();
        if (existing.Count > 0) Db.CmsArticleCategories.RemoveRange(existing);
        foreach (var categoryId in (categoryIds ?? Enumerable.Empty<int>()).Distinct())
            Db.CmsArticleCategories.Add(new CmsArticleCategory { ArticleId = articleId, CategoryId = categoryId });
        await Db.SaveChangesAsync();
    }

    /// <summary>同步文章标签关联：先清空后重建（去重）</summary>
    public virtual async Task SyncTagsAsync(int articleId, IEnumerable<int> tagIds)
    {
        var existing = await Db.CmsArticleTags.Where(at => at.ArticleId == articleId).ToListAsync();
        if (existing.Count > 0) Db.CmsArticleTags.RemoveRange(existing);
        foreach (var tagId in (tagIds ?? Enumerable.Empty<int>()).Distinct())
            Db.CmsArticleTags.Add(new CmsArticleTag { ArticleId = articleId, TagId = tagId });
        await Db.SaveChangesAsync();
    }

    /// <summary>批量删除文章时同步清理类目/标签关联</summary>
    public override async Task<int> DeleteByPrimaryKeysAsync(string ids)
    {
        if (string.IsNullOrWhiteSpace(ids)) return 0;
        var idList = new List<int>();
        foreach (var part in ids.Split(new[] { '-', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part, out var id)) idList.Add(id);
        if (idList.Count == 0) return 0;
        var categories = await Db.CmsArticleCategories.Where(ac => idList.Contains(ac.ArticleId)).ToListAsync();
        if (categories.Count > 0) Db.CmsArticleCategories.RemoveRange(categories);
        var tags = await Db.CmsArticleTags.Where(at => idList.Contains(at.ArticleId)).ToListAsync();
        if (tags.Count > 0) Db.CmsArticleTags.RemoveRange(tags);
        await Db.SaveChangesAsync();
        return await base.DeleteByPrimaryKeysAsync(ids);
    }
}

public class CmsArticleCategoryService : BaseService<CmsArticleCategory>
{
    public CmsArticleCategoryService(ZhengDbContext db) : base(db) { }
}

public class CmsArticleTagService : BaseService<CmsArticleTag>
{
    public CmsArticleTagService(ZhengDbContext db) : base(db) { }
}

public class CmsCategoryService : BaseService<CmsCategory>
{
    public CmsCategoryService(ZhengDbContext db) : base(db) { }
}

public class CmsCategoryTagService : BaseService<CmsCategoryTag>
{
    public CmsCategoryTagService(ZhengDbContext db) : base(db) { }
}

public class CmsCommentService : BaseService<CmsComment>
{
    public CmsCommentService(ZhengDbContext db) : base(db) { }
}

public class CmsMenuService : BaseService<CmsMenu>
{
    public CmsMenuService(ZhengDbContext db) : base(db) { }

    public virtual async Task<CmsMenu> UpAsync(int id)
    {
        var menu = await Set.FirstOrDefaultAsync(m => m.MenuId == id);
        if (menu == null) return null;
        var query = Set.Where(m => m.MenuId != id && m.Orders < menu.Orders);
        query = menu.Pid == null ? query.Where(m => m.Pid == null) : query.Where(m => m.Pid == menu.Pid);
        var up = await query.OrderByDescending(m => m.Orders).FirstOrDefaultAsync();
        if (up == null) return null;
        (up.Orders, menu.Orders) = (menu.Orders, up.Orders);
        await Db.SaveChangesAsync();
        return menu;
    }

    public virtual async Task<CmsMenu> DownAsync(int id)
    {
        var menu = await Set.FirstOrDefaultAsync(m => m.MenuId == id);
        if (menu == null) return null;
        var query = Set.Where(m => m.MenuId != id && m.Orders > menu.Orders);
        query = menu.Pid == null ? query.Where(m => m.Pid == null) : query.Where(m => m.Pid == menu.Pid);
        var down = await query.OrderBy(m => m.Orders).FirstOrDefaultAsync();
        if (down == null) return null;
        (down.Orders, menu.Orders) = (menu.Orders, down.Orders);
        await Db.SaveChangesAsync();
        return menu;
    }
}

public class CmsPageService : BaseService<CmsPage>
{
    public CmsPageService(ZhengDbContext db) : base(db) { }
}

public class CmsSettingService : BaseService<CmsSetting>
{
    public CmsSettingService(ZhengDbContext db) : base(db) { }
}

public class CmsSystemService : BaseService<CmsSystem>
{
    public CmsSystemService(ZhengDbContext db) : base(db) { }
}

public class CmsTagService : BaseService<CmsTag>
{
    public CmsTagService(ZhengDbContext db) : base(db) { }
}

public class CmsTopicService : BaseService<CmsTopic>
{
    public CmsTopicService(ZhengDbContext db) : base(db) { }
}
