using Microsoft.AspNetCore.Authorization;
using System.Linq.Expressions;
using Microsoft.AspNetCore.Mvc;
using Zheng.Common;
using Zheng.Data;
using Zheng.Data.Entities;
using Zheng.Upms;

namespace Zheng.Cms;

[Authorize]
public abstract class CmsAdminBaseController : ControllerBase
{
    protected IActionResult Spa() => AdminUi.Page(HttpContext);
    protected static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    protected static async Task<object> Paged<T>(BaseService<T> service, int offset, int limit, string sort, string order,
        Expression<Func<T, bool>> where = null)
        where T : class
    {
        var rows = await service.SelectByOffsetAsync(offset, limit, where, sort, order);
        var total = await service.CountAsync(where);
        return new { rows, total };
    }
}

[Authorize]
public class CmsArticleController : CmsAdminBaseController
{
    private readonly CmsArticleService _service;
    private readonly CmsArticleCategoryService _articleCategoryService;
    private readonly CmsArticleTagService _articleTagService;
    private readonly CmsCategoryService _categoryService;
    private readonly CmsTagService _tagService;

    public CmsArticleController(CmsArticleService service, CmsArticleCategoryService articleCategoryService,
        CmsArticleTagService articleTagService, CmsCategoryService categoryService, CmsTagService tagService)
    {
        _service = service;
        _articleCategoryService = articleCategoryService;
        _articleTagService = articleTagService;
        _categoryService = categoryService;
        _tagService = tagService;
    }

    [HttpGet("/manage/article/index")]
    [RequiresPermissions("cms:article:read")]
    [ApiOperation("文章首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/article/list")]
    [RequiresPermissions("cms:article:read")]
    [ApiOperation("文章列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string search = "", string sort = null, string order = null)
        => await Paged(_service, offset, limit, sort, order,
            string.IsNullOrWhiteSpace(search) ? null : a => a.Title != null && a.Title.Contains(search));

    /// <summary>文章类目/标签关联回显：id=0 表示新增场景，返回可选项与空选择</summary>
    [HttpGet("/manage/article/relations/{id:int}")]
    [RequiresPermissions("cms:article:read")]
    [ApiOperation("文章类目与标签关联")]
    public async Task<object> Relations(int id)
    {
        var categories = await _categoryService.SelectListAsync(null, "orders", "asc");
        var tags = await _tagService.SelectListAsync(null, "orders", "asc");
        var article = id > 0 ? await _service.SelectByPrimaryKeyAsync(id) : null;
        var categoryIds = id > 0
            ? (await _articleCategoryService.SelectListAsync(ac => ac.ArticleId == id)).Select(ac => ac.CategoryId).ToList()
            : new List<int>();
        var tagIds = id > 0
            ? (await _articleTagService.SelectListAsync(at => at.ArticleId == id)).Select(at => at.TagId).ToList()
            : new List<int>();
        return new { article, categories, tags, categoryIds, tagIds };
    }

    [HttpGet("/manage/article/create")]
    [RequiresPermissions("cms:article:create")]
    [ApiOperation("新增文章")]
    public IActionResult CreateGet() => Spa();

    [HttpPost("/manage/article/create")]
    [RequiresPermissions("cms:article:create")]
    [ApiOperation("新增文章")]
    public async Task<object> Create(CmsArticle cmsArticle, int[] categoryIds = null, int[] tagIds = null, int syncRelations = 0)
    {
        var validator = new Validator().Length(cmsArticle.Title, 1, 200, "标题");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        var time = NowMs();
        cmsArticle.Ctime = time;
        cmsArticle.Orders = time;
        cmsArticle.Readnumber = 0;
        cmsArticle.Type ??= 1;
        cmsArticle.Allowcomments ??= 1;
        cmsArticle.Status ??= 1;
        var count = await _service.InsertSelectiveAsync(cmsArticle);
        if (syncRelations == 1 && cmsArticle.ArticleId > 0)
        {
            await _service.SyncCategoriesAsync(cmsArticle.ArticleId, categoryIds);
            await _service.SyncTagsAsync(cmsArticle.ArticleId, tagIds);
        }
        return new CmsResult(CmsResultConstant.SUCCESS, count);
    }

    [HttpGet("/manage/article/delete/{ids}")]
    [RequiresPermissions("cms:article:delete")]
    [ApiOperation("删除文章")]
    public async Task<object> Delete(string ids)
        => new CmsResult(CmsResultConstant.SUCCESS, await _service.DeleteByPrimaryKeysAsync(ids));

    [HttpGet("/manage/article/update/{id:int}")]
    [RequiresPermissions("cms:article:update")]
    [ApiOperation("修改文章")]
    public IActionResult UpdateGet(int id) => Spa();

    [HttpPost("/manage/article/update/{id:int}")]
    [RequiresPermissions("cms:article:update")]
    [ApiOperation("修改文章")]
    public async Task<object> Update(int id, CmsArticle cmsArticle, int[] categoryIds = null, int[] tagIds = null, int syncRelations = 0)
    {
        var validator = new Validator().Length(cmsArticle.Title, 1, 200, "标题");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        cmsArticle.ArticleId = id;
        var count = await _service.UpdateByPrimaryKeySelectiveAsync(cmsArticle);
        if (syncRelations == 1)
        {
            await _service.SyncCategoriesAsync(id, categoryIds);
            await _service.SyncTagsAsync(id, tagIds);
        }
        return new CmsResult(CmsResultConstant.SUCCESS, count);
    }
}

[Authorize]
public class CmsCategoryController : CmsAdminBaseController
{
    private readonly CmsCategoryService _service;
    public CmsCategoryController(CmsCategoryService service) => _service = service;

    [HttpGet("/manage/category/index")]
    [RequiresPermissions("cms:category:read")]
    [ApiOperation("类目首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/category/list")]
    [RequiresPermissions("cms:category:read")]
    [ApiOperation("类目列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string search = "", string sort = null, string order = null)
        => await Paged(_service, offset, limit, sort, order,
            string.IsNullOrWhiteSpace(search) ? null : c => c.Name != null && c.Name.Contains(search));

    [HttpGet("/manage/category/create")]
    [RequiresPermissions("cms:category:create")]
    [ApiOperation("新增类目")]
    public IActionResult CreateGet() => Spa();

    [HttpPost("/manage/category/create")]
    [RequiresPermissions("cms:category:create")]
    [ApiOperation("新增类目")]
    public async Task<object> Create(CmsCategory entity)
    {
        var validator = new Validator().Length(entity.Name, 1, 20, "名称");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        var time = NowMs();
        entity.Ctime = time;
        entity.Orders = time;
        entity.Type ??= 1;
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.InsertSelectiveAsync(entity));
    }

    [HttpGet("/manage/category/delete/{ids}")]
    [RequiresPermissions("cms:category:delete")]
    [ApiOperation("删除类目")]
    public async Task<object> Delete(string ids)
        => new CmsResult(CmsResultConstant.SUCCESS, await _service.DeleteByPrimaryKeysAsync(ids));

    [HttpGet("/manage/category/update/{id:int}")]
    [RequiresPermissions("cms:category:update")]
    [ApiOperation("修改类目")]
    public IActionResult UpdateGet(int id) => Spa();

    [HttpPost("/manage/category/update/{id:int}")]
    [RequiresPermissions("cms:category:update")]
    [ApiOperation("修改类目")]
    public async Task<object> Update(int id, CmsCategory entity)
    {
        var validator = new Validator().Length(entity.Name, 1, 20, "名称");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        entity.CategoryId = id;
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.UpdateByPrimaryKeySelectiveAsync(entity));
    }
}

[Authorize]
public class CmsCommentController : CmsAdminBaseController
{
    private readonly CmsCommentService _service;
    public CmsCommentController(CmsCommentService service) => _service = service;

    [HttpGet("/manage/comment/index")]
    [RequiresPermissions("cms:comment:read")]
    [ApiOperation("评论首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/comment/list")]
    [RequiresPermissions("cms:comment:read")]
    [ApiOperation("评论列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string search = "", string sort = null, string order = null)
        => await Paged(_service, offset, limit, sort, order,
            string.IsNullOrWhiteSpace(search) ? null : c => c.Content != null && c.Content.Contains(search));

    [HttpGet("/manage/comment/create")]
    [RequiresPermissions("cms:comment:create")]
    [ApiOperation("新增评论")]
    public IActionResult CreateGet() => Spa();

    [HttpPost("/manage/comment/create")]
    [RequiresPermissions("cms:comment:create")]
    [ApiOperation("新增评论")]
    public async Task<object> Create(CmsComment cmsComment)
    {
        cmsComment.Ctime = NowMs();
        cmsComment.Status ??= 1;
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.InsertSelectiveAsync(cmsComment));
    }

    [HttpGet("/manage/comment/delete/{ids}")]
    [RequiresPermissions("cms:comment:delete")]
    [ApiOperation("删除评论")]
    public async Task<object> Delete(string ids)
        => new CmsResult(CmsResultConstant.SUCCESS, await _service.DeleteByPrimaryKeysAsync(ids));

    [HttpGet("/manage/comment/update/{id:int}")]
    [RequiresPermissions("cms:comment:update")]
    [ApiOperation("修改评论")]
    public IActionResult UpdateGet(int id) => Spa();

    [HttpPost("/manage/comment/update/{id:int}")]
    [RequiresPermissions("cms:comment:update")]
    [ApiOperation("修改评论")]
    public async Task<object> Update(int id, CmsComment cmsComment)
    {
        cmsComment.CommentId = id;
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.UpdateByPrimaryKeySelectiveAsync(cmsComment));
    }
}

[Authorize]
public class CmsMenuController : CmsAdminBaseController
{
    private readonly CmsMenuService _service;
    public CmsMenuController(CmsMenuService service) => _service = service;

    [HttpGet("/manage/menu/index")]
    [RequiresPermissions("cms:menu:read")]
    [ApiOperation("菜单首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/menu/list")]
    [RequiresPermissions("cms:menu:read")]
    [ApiOperation("菜单列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string sort = null, string order = null)
        => await Paged(_service, offset, limit, sort, order);

    [HttpGet("/manage/menu/create")]
    [RequiresPermissions("cms:menu:create")]
    [ApiOperation("新增菜单")]
    public IActionResult CreateGet() => Spa();

    [HttpPost("/manage/menu/create")]
    [RequiresPermissions("cms:menu:create")]
    [ApiOperation("新增菜单")]
    public async Task<object> Create(CmsMenu cmsMenu)
    {
        var validator = new Validator().Length(cmsMenu.Name, 1, 20, "名称");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        cmsMenu.Orders = NowMs();
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.InsertSelectiveAsync(cmsMenu));
    }

    [HttpGet("/manage/menu/delete/{ids}")]
    [RequiresPermissions("cms:menu:delete")]
    [ApiOperation("删除菜单")]
    public async Task<object> Delete(string ids)
        => new CmsResult(CmsResultConstant.SUCCESS, await _service.DeleteByPrimaryKeysAsync(ids));

    [HttpGet("/manage/menu/update/{id:int}")]
    [RequiresPermissions("cms:menu:update")]
    [ApiOperation("修改菜单")]
    public IActionResult UpdateGet(int id) => Spa();

    [HttpPost("/manage/menu/update/{id:int}")]
    [RequiresPermissions("cms:menu:update")]
    [ApiOperation("修改菜单")]
    public async Task<object> Update(int id, CmsMenu cmsMenu)
    {
        var validator = new Validator().Length(cmsMenu.Name, 1, 20, "名称");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        cmsMenu.MenuId = id;
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.UpdateByPrimaryKeySelectiveAsync(cmsMenu));
    }

    [HttpGet("/manage/menu/up/{id:int}")]
    [RequiresPermissions("cms:menu:up")]
    [ApiOperation("上移菜单")]
    public async Task<object> Up(int id)
    {
        var existing = await _service.SelectByPrimaryKeyAsync(id);
        if (existing == null) return new CmsResult(CmsResultConstant.INVALID_PARAMETER, "无效参数！");
        var moved = await _service.UpAsync(id);
        return moved == null
            ? new CmsResult(CmsResultConstant.FAILED, "不能上移了！")
            : new CmsResult(CmsResultConstant.SUCCESS, 1);
    }

    [HttpGet("/manage/menu/down/{id:int}")]
    [RequiresPermissions("cms:menu:down")]
    [ApiOperation("下移菜单")]
    public async Task<object> Down(int id)
    {
        var existing = await _service.SelectByPrimaryKeyAsync(id);
        if (existing == null) return new CmsResult(CmsResultConstant.INVALID_PARAMETER, "无效参数！");
        var moved = await _service.DownAsync(id);
        return moved == null
            ? new CmsResult(CmsResultConstant.FAILED, "不能下移了！")
            : new CmsResult(CmsResultConstant.SUCCESS, 1);
    }
}

[Authorize]
public class CmsPageController : CmsAdminBaseController
{
    private readonly CmsPageService _service;
    public CmsPageController(CmsPageService service) => _service = service;

    [HttpGet("/manage/page/index")]
    [RequiresPermissions("cms:page:read")]
    [ApiOperation("页面首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/page/list")]
    [RequiresPermissions("cms:page:read")]
    [ApiOperation("页面列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string search = "", string sort = null, string order = null)
        => await Paged(_service, offset, limit, sort, order,
            string.IsNullOrWhiteSpace(search) ? null : p => p.Title != null && p.Title.Contains(search));

    [HttpGet("/manage/page/create")]
    [RequiresPermissions("cms:page:create")]
    [ApiOperation("新增页面")]
    public IActionResult CreateGet() => Spa();

    [HttpPost("/manage/page/create")]
    [RequiresPermissions("cms:page:create")]
    [ApiOperation("新增页面")]
    public async Task<object> Create(CmsPage entity)
    {
        var validator = new Validator().Length(entity.Title, 1, 20, "标题");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        var time = NowMs();
        entity.Ctime = time;
        entity.Orders = time;
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.InsertSelectiveAsync(entity));
    }

    [HttpGet("/manage/page/delete/{ids}")]
    [RequiresPermissions("cms:page:delete")]
    [ApiOperation("删除页面")]
    public async Task<object> Delete(string ids)
        => new CmsResult(CmsResultConstant.SUCCESS, await _service.DeleteByPrimaryKeysAsync(ids));

    [HttpGet("/manage/page/update/{id:int}")]
    [RequiresPermissions("cms:page:update")]
    [ApiOperation("修改页面")]
    public IActionResult UpdateGet(int id) => Spa();

    [HttpPost("/manage/page/update/{id:int}")]
    [RequiresPermissions("cms:page:update")]
    [ApiOperation("修改页面")]
    public async Task<object> Update(int id, CmsPage entity)
    {
        var validator = new Validator().Length(entity.Title, 1, 20, "标题");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        entity.PageId = id;
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.UpdateByPrimaryKeySelectiveAsync(entity));
    }
}

[Authorize]
public class CmsSettingController : CmsAdminBaseController
{
    private readonly CmsSettingService _service;
    public CmsSettingController(CmsSettingService service) => _service = service;

    [HttpGet("/manage/setting/index")]
    [RequiresPermissions("cms:setting:read")]
    [ApiOperation("配置首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/setting/list")]
    [RequiresPermissions("cms:setting:read")]
    [ApiOperation("配置列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string search = "", string sort = null, string order = null)
        => await Paged(_service, offset, limit, sort, order,
            string.IsNullOrWhiteSpace(search) ? null : s => s.SettingKey != null && s.SettingKey.Contains(search));

    [HttpGet("/manage/setting/create")]
    [RequiresPermissions("cms:setting:create")]
    [ApiOperation("新增配置")]
    public IActionResult CreateGet() => Spa();

    [HttpPost("/manage/setting/create")]
    [RequiresPermissions("cms:setting:create")]
    [ApiOperation("新增配置")]
    public async Task<object> Create(CmsSetting entity)
    {
        var validator = new Validator().Length(entity.SettingKey, 1, 20, "键");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.InsertSelectiveAsync(entity));
    }

    [HttpGet("/manage/setting/delete/{ids}")]
    [RequiresPermissions("cms:setting:delete")]
    [ApiOperation("删除配置")]
    public async Task<object> Delete(string ids)
        => new CmsResult(CmsResultConstant.SUCCESS, await _service.DeleteByPrimaryKeysAsync(ids));

    [HttpGet("/manage/setting/update/{id:int}")]
    [RequiresPermissions("cms:setting:update")]
    [ApiOperation("修改配置")]
    public IActionResult UpdateGet(int id) => Spa();

    [HttpPost("/manage/setting/update/{id:int}")]
    [RequiresPermissions("cms:setting:update")]
    [ApiOperation("修改配置")]
    public async Task<object> Update(int id, CmsSetting entity)
    {
        var validator = new Validator().Length(entity.SettingKey, 1, 20, "键");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        entity.SettingId = id;
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.UpdateByPrimaryKeySelectiveAsync(entity));
    }
}

[Authorize]
public class CmsTagController : CmsAdminBaseController
{
    private readonly CmsTagService _service;
    public CmsTagController(CmsTagService service) => _service = service;

    [HttpGet("/manage/tag/index")]
    [RequiresPermissions("cms:tag:read")]
    [ApiOperation("标签首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/tag/list")]
    [RequiresPermissions("cms:tag:read")]
    [ApiOperation("标签列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string search = "", string sort = null, string order = null)
        => await Paged(_service, offset, limit, sort, order,
            string.IsNullOrWhiteSpace(search) ? null : t => t.Name != null && t.Name.Contains(search));

    [HttpGet("/manage/tag/create")]
    [RequiresPermissions("cms:tag:create")]
    [ApiOperation("新增标签")]
    public IActionResult CreateGet() => Spa();

    [HttpPost("/manage/tag/create")]
    [RequiresPermissions("cms:tag:create")]
    [ApiOperation("新增标签")]
    public async Task<object> Create(CmsTag entity)
    {
        var validator = new Validator().Length(entity.Name, 1, 20, "名称");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        var time = NowMs();
        entity.Ctime = time;
        entity.Orders = time;
        entity.Type ??= 1;
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.InsertSelectiveAsync(entity));
    }

    [HttpGet("/manage/tag/delete/{ids}")]
    [RequiresPermissions("cms:tag:delete")]
    [ApiOperation("删除标签")]
    public async Task<object> Delete(string ids)
        => new CmsResult(CmsResultConstant.SUCCESS, await _service.DeleteByPrimaryKeysAsync(ids));

    [HttpGet("/manage/tag/update/{id:int}")]
    [RequiresPermissions("cms:tag:update")]
    [ApiOperation("修改标签")]
    public IActionResult UpdateGet(int id) => Spa();

    [HttpPost("/manage/tag/update/{id:int}")]
    [RequiresPermissions("cms:tag:update")]
    [ApiOperation("修改标签")]
    public async Task<object> Update(int id, CmsTag entity)
    {
        var validator = new Validator().Length(entity.Name, 1, 20, "名称");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        entity.TagId = id;
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.UpdateByPrimaryKeySelectiveAsync(entity));
    }
}

[Authorize]
public class CmsTopicController : CmsAdminBaseController
{
    private readonly CmsTopicService _service;
    public CmsTopicController(CmsTopicService service) => _service = service;

    [HttpGet("/manage/topic/index")]
    [RequiresPermissions("cms:topic:read")]
    [ApiOperation("专题首页")]
    public IActionResult Index() => Spa();

    [HttpGet("/manage/topic/list")]
    [RequiresPermissions("cms:topic:read")]
    [ApiOperation("专题列表")]
    public async Task<object> List(int offset = 0, int limit = 10, string search = "", string sort = null, string order = null)
        => await Paged(_service, offset, limit, sort, order,
            string.IsNullOrWhiteSpace(search) ? null : t => t.Title != null && t.Title.Contains(search));

    [HttpGet("/manage/topic/create")]
    [RequiresPermissions("cms:topic:create")]
    [ApiOperation("新增专题")]
    public IActionResult CreateGet() => Spa();

    [HttpPost("/manage/topic/create")]
    [RequiresPermissions("cms:topic:create")]
    [ApiOperation("新增专题")]
    public async Task<object> Create(CmsTopic entity)
    {
        var validator = new Validator().Length(entity.Title, 1, 100, "标题");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        entity.Ctime = NowMs();
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.InsertSelectiveAsync(entity));
    }

    [HttpGet("/manage/topic/delete/{ids}")]
    [RequiresPermissions("cms:topic:delete")]
    [ApiOperation("删除专题")]
    public async Task<object> Delete(string ids)
        => new CmsResult(CmsResultConstant.SUCCESS, await _service.DeleteByPrimaryKeysAsync(ids));

    [HttpGet("/manage/topic/update/{id:int}")]
    [RequiresPermissions("cms:topic:update")]
    [ApiOperation("修改专题")]
    public IActionResult UpdateGet(int id) => Spa();

    [HttpPost("/manage/topic/update/{id:int}")]
    [RequiresPermissions("cms:topic:update")]
    [ApiOperation("修改专题")]
    public async Task<object> Update(int id, CmsTopic entity)
    {
        var validator = new Validator().Length(entity.Title, 1, 100, "标题");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        entity.TopicId = id;
        return new CmsResult(CmsResultConstant.SUCCESS, await _service.UpdateByPrimaryKeySelectiveAsync(entity));
    }
}
