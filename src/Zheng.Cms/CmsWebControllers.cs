using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Linq.Expressions;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Zheng.Common;
using Zheng.Data.Entities;

namespace Zheng.Cms;

/// <summary>
/// CMS 前台控制器基类。原项目返回 Thymeleaf 视图，.NET 端以等价 JSON 数据结构返回（字段与模板模型一致）。
/// </summary>
public abstract class CmsWebBaseController : ControllerBase
{
    protected readonly CmsArticleService ArticleService;
    protected readonly CmsCategoryService CategoryService;
    protected readonly CmsTagService TagService;
    protected readonly CmsSystemService SystemService;
    protected readonly CmsCommentService CommentService;

    protected CmsWebBaseController(CmsArticleService articleService, CmsCategoryService categoryService,
        CmsTagService tagService, CmsSystemService systemService, CmsCommentService commentService)
    {
        ArticleService = articleService;
        CategoryService = categoryService;
        TagService = tagService;
        SystemService = systemService;
        CommentService = commentService;
    }

    /// <summary>浏览器页面请求（Accept 包含 text/html）返回公开站点 SPA；API 请求返回 JSON</summary>
    protected bool WantsHtml()
    {
        if (Request.Query.TryGetValue("format", out var format) &&
            string.Equals(format.ToString(), "json", StringComparison.OrdinalIgnoreCase))
            return false;
        var accept = Request.Headers.Accept.ToString();
        return accept.IndexOf("text/html", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    protected async Task<HomePageData> HomeDataAsync()
    {
        var systems = await SystemService.SelectListAsync(null, "orders", "asc");
        var categories = await CategoryService.SelectListAsync(null, "orders", "asc");
        var tags = await TagService.SelectListAsync(null, "orders", "asc");
        var latest = await ArticleService.SelectByOffsetAsync(0, 5, a => a.Status == 1, "ctime", "desc");
        return new HomePageData { Systems = systems, Categories = categories, Tags = tags, LatestArticles = latest };
    }

    /// <summary>按系统查询已发布文章阅读数排行（readnumber desc，取前 limit 篇）</summary>
    protected async Task<List<CmsArticle>> HotArticlesAsync(int? systemId, int limit = 5)
    {
        if (!systemId.HasValue) return new List<CmsArticle>();
        var sid = systemId.Value;
        return await ArticleService.SelectByOffsetAsync(0, limit,
            a => a.Status == 1 && a.SystemId == sid, "readnumber", "desc");
    }

    protected async Task<ChannelPageData> ChannelDataAsync(string code, int page, string sort, string order)
    {
        if (page < 1) page = 1;
        if (string.IsNullOrWhiteSpace(sort)) sort = "orders";
        if (string.IsNullOrWhiteSpace(order)) order = "desc";
        var system = await SystemService.SelectFirstAsync(s => s.Code == code);
        if (system == null)
            return new ChannelPageData
            {
                Categories = new List<CmsCategory>(), Tags = new List<CmsTag>(),
                Articles = new List<CmsArticle>(), HotArticles = new List<CmsArticle>(), Page = page, Rows = 10
            };
        var categories = await CategoryService.SelectListAsync(c => c.SystemId == system.SystemId, "orders", "asc");
        var tags = await TagService.SelectListAsync(t => t.SystemId == system.SystemId, "orders", "asc");
        var offset = (page - 1) * 10;
        var articles = await ArticleService.SelectByOffsetAsync(offset, 10,
            a => a.Status == 1 && a.SystemId == system.SystemId, sort, order);
        var total = await ArticleService.CountAsync(a => a.Status == 1 && a.SystemId == system.SystemId);
        var hot = await HotArticlesAsync(system.SystemId);
        return new ChannelPageData
        {
            System = system, Categories = categories, Tags = tags, Articles = articles,
            HotArticles = hot, Total = total, Page = page, Rows = 10
        };
    }

    protected async Task<IActionResult> ChannelPageOrJsonAsync(string code, int page, string sort, string order)
    {
        var data = await ChannelDataAsync(code, page, sort, order);
        if (!WantsHtml()) return Ok(data);
        var name = data.System?.Name;
        var desc = string.IsNullOrWhiteSpace(name) ? null : $"zheng CMS {name}频道，汇总{name}分类、标签与最新文章。";
        return PublicUi.Page(HttpContext, name, desc, CmsServerRender.Channel(data, code, Request.Path.Value));
    }

    protected async Task<CategoryPageData> CategoryDataAsync(string code, string alias, int page)
    {
        if (page < 1) page = 1;
        var system = await SystemService.SelectFirstAsync(s => s.Code == code);
        var category = system == null ? null : await CategoryService.SelectFirstAsync(c => c.SystemId == system.SystemId && c.Alias == alias);
        var hot = await HotArticlesAsync(system?.SystemId);
        if (category == null)
            return new CategoryPageData { System = system, Articles = new List<CmsArticle>(), HotArticles = hot, Page = page, Rows = 10 };
        var offset = (page - 1) * 10;
        var articles = await ArticleService.SelectCmsArticlesByCategoryIdAsync(category.CategoryId, offset, 10);
        var total = await ArticleService.CountByCategoryIdAsync(category.CategoryId);
        return new CategoryPageData { System = system, Category = category, Articles = articles, HotArticles = hot, Total = total, Page = page, Rows = 10 };
    }

    protected async Task<IActionResult> CategoryPageOrJsonAsync(string code, string section, string alias, int page)
    {
        var data = await CategoryDataAsync(code, alias, page);
        if (!WantsHtml()) return Ok(data);
        var name = data.Category?.Name;
        string desc = null;
        if (!string.IsNullOrWhiteSpace(name))
        {
            desc = $"zheng CMS {section}分类：{name}";
            if (!string.IsNullOrWhiteSpace(data.Category.Description)) desc += " - " + data.Category.Description.Trim();
        }
        var (categories, tags) = await SidebarAsync(data.System?.SystemId);
        return PublicUi.Page(HttpContext, name, desc, CmsServerRender.Category(data, code, alias, Request.Path.Value, categories, tags));
    }

    protected async Task<TagPageData> TagDataAsync(string code, string alias, int page)
    {
        if (page < 1) page = 1;
        var system = await SystemService.SelectFirstAsync(s => s.Code == code);
        var tag = system == null ? null : await TagService.SelectFirstAsync(t => t.SystemId == system.SystemId && t.Alias == alias);
        var hot = await HotArticlesAsync(system?.SystemId);
        if (tag == null)
            return new TagPageData { System = system, Articles = new List<CmsArticle>(), HotArticles = hot, Page = page, Rows = 10 };
        var offset = (page - 1) * 10;
        var articles = await ArticleService.SelectCmsArticlesByTagIdAsync(tag.TagId, offset, 10);
        var total = await ArticleService.CountByTagIdAsync(tag.TagId);
        return new TagPageData { System = system, Tag = tag, Articles = articles, HotArticles = hot, Total = total, Page = page, Rows = 10 };
    }

    protected async Task<IActionResult> TagPageOrJsonAsync(string code, string section, string alias, int page)
    {
        var data = await TagDataAsync(code, alias, page);
        if (!WantsHtml()) return Ok(data);
        var name = data.Tag?.Name;
        string desc = null;
        if (!string.IsNullOrWhiteSpace(name))
        {
            desc = $"zheng CMS {section}标签：{name}";
            if (!string.IsNullOrWhiteSpace(data.Tag.Description)) desc += " - " + data.Tag.Description.Trim();
        }
        var (categories, tags) = await SidebarAsync(data.System?.SystemId);
        return PublicUi.Page(HttpContext, name, desc, CmsServerRender.Tag(data, code, alias, Request.Path.Value, categories, tags));
    }

    /// <summary>侧栏类目与标签（仅 HTML 首屏渲染需要，JSON 请求不额外查询）</summary>
    protected async Task<(List<CmsCategory> Categories, List<CmsTag> Tags)> SidebarAsync(int? systemId)
    {
        if (!systemId.HasValue) return (new List<CmsCategory>(), new List<CmsTag>());
        var sid = systemId.Value;
        var categories = await CategoryService.SelectListAsync(c => c.SystemId == sid, "orders", "asc");
        var tags = await TagService.SelectListAsync(t => t.SystemId == sid, "orders", "asc");
        return (categories, tags);
    }

    protected async Task<ArticlePageData> ArticleDataAsync(string code, int articleId)
    {
        var article = await ArticleService.SelectByPrimaryKeyAsync(articleId);
        if (article != null)
        {
            var updated = await ArticleService.IncrementReadNumberAsync(articleId);
            if (updated > 0) article.Readnumber += 1;
        }
        var system = await SystemService.SelectFirstAsync(s => s.Code == code);
        List<CmsComment> comments;
        var commentTotal = 0;
        if (system == null)
        {
            comments = new List<CmsComment>();
        }
        else
        {
            var systemId = system.SystemId;
            commentTotal = (int)await CommentService.CountAsync(c => c.SystemId == systemId && c.ArticleId == articleId && c.Status == 1);
            comments = await CommentService.SelectByOffsetAsync(0, 50, c => c.SystemId == systemId && c.ArticleId == articleId && c.Status == 1, "ctime", "desc");
        }
        var hot = await HotArticlesAsync(system?.SystemId);
        var related = article == null
            ? new List<CmsArticle>()
            : await ArticleService.SelectRelatedArticlesAsync(articleId, system?.SystemId);
        CmsArticle prev = null, next = null;
        if (article != null && article.SystemId.HasValue)
        {
            var sid = article.SystemId.Value;
            var siblings = await ArticleService.SelectListAsync(a => a.Status == 1 && a.SystemId == sid, "ctime", "asc");
            var idx = siblings.FindIndex(a => a.ArticleId == article.ArticleId);
            if (idx > 0) prev = siblings[idx - 1];
            if (idx >= 0 && idx < siblings.Count - 1) next = siblings[idx + 1];
        }
        return new ArticlePageData
        {
            Article = article, System = system, Comments = comments,
            HotArticles = hot, RelatedArticles = related,
            PrevArticle = prev, NextArticle = next,
            CommentTotal = commentTotal
        };
    }

    /// <summary>详情页 HTML 使用文章标题/页面标题生成 SEO 元信息并输出首屏内容，JSON 请求返回原数据结构</summary>
    protected async Task<IActionResult> ArticlePageOrJsonAsync(string code, int articleId, string section)
    {
        var data = await ArticleDataAsync(code, articleId);
        if (!WantsHtml()) return Ok(data);
        var title = data.Article?.Title;
        var desc = string.IsNullOrWhiteSpace(title) ? null : $"zheng CMS {section}：{title}";
        var (categories, tags) = await SidebarAsync(data.System?.SystemId);
        return PublicUi.Page(HttpContext, title, desc, CmsServerRender.Article(data, code, categories, tags));
    }

    protected async Task<object> AddCommentAsync(string code, int articleId, CmsComment cmsComment)
    {
        var content = (cmsComment.Content ?? "").Trim();
        var validator = new Validator().Length(content, 1, 1000, "内容");
        if (!validator.IsSuccess) return new CmsResult(CmsResultConstant.INVALID_LENGTH, validator.Errors);
        var system = await SystemService.SelectFirstAsync(s => s.Code == code);
        var ip = RequestUtil.GetIpAddr(HttpContext);
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var duplicate = await CommentService.SelectFirstAsync(c =>
            c.ArticleId == articleId && c.Ip == ip && c.Content == content && c.Ctime > now - 10000);
        if (duplicate != null) return new CmsResult(CmsResultConstant.FAILED, "请勿重复提交评论");
        cmsComment.Content = content;
        cmsComment.Ctime = now;
        cmsComment.ArticleId = articleId;
        cmsComment.UserId = 1;
        cmsComment.Status = 1;
        cmsComment.Ip = ip;
        cmsComment.Agent = Request.Headers["User-Agent"].FirstOrDefault();
        cmsComment.SystemId = system?.SystemId;
        var count = await CommentService.InsertSelectiveAsync(cmsComment);
        return new CmsResult(CmsResultConstant.SUCCESS, count);
    }
}

public class CmsIndexController : CmsWebBaseController
{
    public CmsIndexController(CmsArticleService articleService, CmsCategoryService categoryService,
        CmsTagService tagService, CmsSystemService systemService, CmsCommentService commentService)
        : base(articleService, categoryService, tagService, systemService, commentService) { }

    [HttpGet("/")]
    [ApiOperation("网站首页")]
    public async Task<IActionResult> Index()
    {
        var data = await HomeDataAsync();
        if (!WantsHtml()) return Ok(data);
        return PublicUi.Page(HttpContext, null, null, CmsServerRender.Home(data));
    }
}

public class BlogController : CmsWebBaseController
{
    private const string Code = "blog";

    public BlogController(CmsArticleService articleService, CmsCategoryService categoryService,
        CmsTagService tagService, CmsSystemService systemService, CmsCommentService commentService)
        : base(articleService, categoryService, tagService, systemService, commentService) { }

    [HttpGet("/blog")]
    public Task<IActionResult> Index(int page = 1, string sort = "orders", string order = "desc")
        => ChannelPageOrJsonAsync(Code, page, sort, order);

    [HttpGet("/blog/category/{alias}")]
    public Task<IActionResult> Category(string alias, int page = 1)
        => CategoryPageOrJsonAsync(Code, "博客", alias, page);

    [HttpGet("/blog/tag/{alias}")]
    public Task<IActionResult> Tag(string alias, int page = 1)
        => TagPageOrJsonAsync(Code, "博客", alias, page);

    [HttpGet("/blog/details/{articleId:int}")]
    public Task<IActionResult> Details(int articleId)
        => ArticlePageOrJsonAsync(Code, articleId, "博客文章");

    [HttpPost("/blog/comment/{articleId:int}")]
    [EnableRateLimiting("comment")]
    public Task<object> Comment(int articleId, CmsComment cmsComment)
        => AddCommentAsync(Code, articleId, cmsComment);
}

public class NewsController : CmsWebBaseController
{
    private const string Code = "news";

    public NewsController(CmsArticleService articleService, CmsCategoryService categoryService,
        CmsTagService tagService, CmsSystemService systemService, CmsCommentService commentService)
        : base(articleService, categoryService, tagService, systemService, commentService) { }

    [HttpGet("/news")]
    public Task<IActionResult> Index(int page = 1, string sort = "orders", string order = "desc")
        => ChannelPageOrJsonAsync(Code, page, sort, order);

    [HttpGet("/news/category/{alias}")]
    public Task<IActionResult> Category(string alias, int page = 1)
        => CategoryPageOrJsonAsync(Code, "资讯", alias, page);

    [HttpGet("/news/tag/{alias}")]
    public Task<IActionResult> Tag(string alias, int page = 1)
        => TagPageOrJsonAsync(Code, "资讯", alias, page);

    [HttpGet("/news/article/{articleId:int}")]
    public Task<IActionResult> Article(int articleId)
        => ArticlePageOrJsonAsync(Code, articleId, "资讯文章");

    [HttpPost("/news/comment/{articleId:int}")]
    [EnableRateLimiting("comment")]
    public Task<object> Comment(int articleId, CmsComment cmsComment)
        => AddCommentAsync(Code, articleId, cmsComment);
}

public class QaController : CmsWebBaseController
{
    private const string Code = "qa";

    public QaController(CmsArticleService articleService, CmsCategoryService categoryService,
        CmsTagService tagService, CmsSystemService systemService, CmsCommentService commentService)
        : base(articleService, categoryService, tagService, systemService, commentService) { }

    [HttpGet("/qa")]
    public Task<IActionResult> Index(int page = 1, string sort = "orders", string order = "desc")
        => ChannelPageOrJsonAsync(Code, page, sort, order);

    [HttpGet("/qa/category/{alias}")]
    public Task<IActionResult> Category(string alias, int page = 1)
        => CategoryPageOrJsonAsync(Code, "问答", alias, page);

    [HttpGet("/qa/tag/{alias}")]
    public Task<IActionResult> Tag(string alias, int page = 1)
        => TagPageOrJsonAsync(Code, "问答", alias, page);

    [HttpGet("/qa/question/{articleId:int}")]
    public Task<IActionResult> Question(int articleId)
        => ArticlePageOrJsonAsync(Code, articleId, "问答");

    [HttpPost("/qa/answer/{articleId:int}")]
    [EnableRateLimiting("comment")]
    public Task<object> Answer(int articleId, CmsComment cmsComment)
        => AddCommentAsync(Code, articleId, cmsComment);
}

public class CmsPageWebController : CmsWebBaseController
{
    private readonly CmsPageService _pageService;

    public CmsPageWebController(CmsArticleService articleService, CmsCategoryService categoryService,
        CmsTagService tagService, CmsSystemService systemService, CmsCommentService commentService,
        CmsPageService pageService)
        : base(articleService, categoryService, tagService, systemService, commentService)
    {
        _pageService = pageService;
    }

    [HttpGet("/page/{alias}")]
    public async Task<IActionResult> Index(string alias)
    {
        var page = await _pageService.SelectFirstAsync(p => p.Alias == alias);
        if (!WantsHtml()) return Ok(new { page });
        var desc = string.IsNullOrWhiteSpace(page?.Title) ? null : $"zheng CMS 单页：{page.Title}";
        return PublicUi.Page(HttpContext, page?.Title, desc, CmsServerRender.Page(page), "wrap single");
    }
}

public class CmsSearchWebController : CmsWebBaseController
{
    public CmsSearchWebController(CmsArticleService articleService, CmsCategoryService categoryService,
        CmsTagService tagService, CmsSystemService systemService, CmsCommentService commentService)
        : base(articleService, categoryService, tagService, systemService, commentService) { }

    [HttpGet("/search/{keyword}")]
    public async Task<IActionResult> Index(string keyword, int page = 1, string sort = "orders", string order = "desc")
    {
        if (page < 1) page = 1;
        var offset = (page - 1) * 10;
        Expression<Func<CmsArticle, bool>> where = a => a.Status == 1 &&
            ((a.Title != null && a.Title.Contains(keyword)) || (a.Description != null && a.Description.Contains(keyword)));
        var articles = await ArticleService.SelectByOffsetAsync(offset, 10, where, sort, order);
        var total = await ArticleService.CountAsync(where);
        if (!WantsHtml()) return Ok(new { keyword, articles, total, page, rows = 10 });
        var systems = await SystemService.SelectListAsync(null, "orders", "asc");
        var data = new SearchPageData { Keyword = keyword, Articles = articles, Total = total, Page = page, Rows = 10 };
        return PublicUi.Page(HttpContext, null, $"zheng CMS 搜索：{keyword}，共找到 {total} 条相关内容。",
            CmsServerRender.Search(data, systems, Request.Path.Value));
    }
}

public class CmsTopicWebController : CmsWebBaseController
{
    private readonly CmsTopicService _topicService;

    public CmsTopicWebController(CmsArticleService articleService, CmsCategoryService categoryService,
        CmsTagService tagService, CmsSystemService systemService, CmsCommentService commentService,
        CmsTopicService topicService)
        : base(articleService, categoryService, tagService, systemService, commentService)
    {
        _topicService = topicService;
    }

    [HttpGet("/topic/list")]
    public async Task<IActionResult> List(int page = 1)
    {
        if (page < 1) page = 1;
        var offset = (page - 1) * 10;
        var topics = await _topicService.SelectByOffsetAsync(offset, 10);
        var total = await _topicService.CountAsync();
        var data = new TopicListPageData { Topics = topics, Total = total, Page = page, Rows = 10 };
        if (!WantsHtml()) return Ok(data);
        return PublicUi.Page(HttpContext, null, null, CmsServerRender.Topics(data, Request.Path.Value), "wrap single");
    }

    [HttpGet("/topic/{topicId:int}")]
    public async Task<IActionResult> Index(int topicId)
    {
        var topic = await _topicService.SelectByPrimaryKeyAsync(topicId);
        if (!WantsHtml()) return Ok(new { topic });
        var desc = string.IsNullOrWhiteSpace(topic?.Title) ? null : $"zheng CMS 专题：{topic.Title}";
        return PublicUi.Page(HttpContext, topic?.Title, desc, CmsServerRender.Topic(topic), "wrap single");
    }
}

/// <summary>公开站点 RSS 2.0 订阅：全部已发布文章或按博客/资讯/问答系统分频道</summary>
public class CmsFeedController : CmsWebBaseController
{
    private readonly CmsPageService _pageService;
    private readonly CmsTopicService _topicService;

    public CmsFeedController(CmsArticleService articleService, CmsCategoryService categoryService,
        CmsTagService tagService, CmsSystemService systemService, CmsCommentService commentService,
        CmsPageService pageService, CmsTopicService topicService)
        : base(articleService, categoryService, tagService, systemService, commentService)
    {
        _pageService = pageService;
        _topicService = topicService;
    }

    [HttpGet("/rss.xml")]
    public Task<IActionResult> All() => BuildFeedAsync(null, "zheng CMS");

    [HttpGet("/robots.txt")]
    public IActionResult Robots()
    {
        var baseUrl = Request.Scheme + "://" + Request.Host;
        var text = "User-agent: *\nAllow: /\nDisallow: /manage/\nDisallow: /sso/\nSitemap: " + baseUrl + "/sitemap.xml\n";
        return Content(text, "text/plain; charset=utf-8");
    }

    [HttpGet("/sitemap.xml")]
    public async Task<IActionResult> Sitemap()
    {
        var baseUrl = Request.Scheme + "://" + Request.Host;
        var urls = new List<(string Loc, long? LastMod)>
        {
            ("/", null), ("/blog", null), ("/news", null), ("/qa", null), ("/topic/list", null)
        };
        var systems = await SystemService.SelectListAsync(null, "orders", "asc");
        var codeById = systems.Where(s => s.SystemId > 0 && !string.IsNullOrEmpty(s.Code))
            .GroupBy(s => s.SystemId).ToDictionary(g => g.Key, g => g.First().Code);
        var categories = await CategoryService.SelectListAsync(null, "orders", "asc");
        foreach (var c in categories)
        {
            if (!c.SystemId.HasValue || string.IsNullOrEmpty(c.Alias) || !codeById.TryGetValue(c.SystemId.Value, out var code)) continue;
            urls.Add(("/" + code + "/category/" + Uri.EscapeDataString(c.Alias), c.Ctime));
        }
        var tags = await TagService.SelectListAsync(null, "orders", "asc");
        foreach (var t in tags)
        {
            if (!t.SystemId.HasValue || string.IsNullOrEmpty(t.Alias) || !codeById.TryGetValue(t.SystemId.Value, out var code)) continue;
            urls.Add(("/" + code + "/tag/" + Uri.EscapeDataString(t.Alias), t.Ctime));
        }
        var articles = await ArticleService.SelectListAsync(a => a.Status == 1, "ctime", "desc");
        foreach (var a in articles)
        {
            var code = a.SystemId.HasValue && codeById.TryGetValue(a.SystemId.Value, out var c) ? c : "blog";
            urls.Add((ArticlePath(code, a.ArticleId), a.Ctime));
        }
        var pages = await _pageService.SelectListAsync(null, "orders", "asc");
        foreach (var p in pages)
        {
            if (!string.IsNullOrEmpty(p.Alias)) urls.Add(("/page/" + Uri.EscapeDataString(p.Alias), p.Ctime));
        }
        var topics = await _topicService.SelectListAsync(null, "orders", "asc");
        foreach (var t in topics) urls.Add(("/topic/" + t.TopicId, t.Ctime));

        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var doc = new XDocument(new XElement(ns + "urlset",
            urls.GroupBy(u => u.Loc).Select(g =>
            {
                var item = g.OrderByDescending(x => x.LastMod.HasValue).First();
                var url = new XElement(ns + "url", new XElement(ns + "loc", baseUrl + item.Loc));
                var lastmod = IsoDate(item.LastMod);
                if (lastmod != null) url.Add(new XElement(ns + "lastmod", lastmod));
                return url;
            })));
        return Content("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + doc.ToString(), "application/xml; charset=utf-8");
    }

    /// <summary>毫秒时间戳转为 sitemap lastmod 使用的 UTC 日期（yyyy-MM-dd）</summary>
    private static string IsoDate(long? ms)
    {
        if (!ms.HasValue || ms.Value <= 0) return null;
        try { return DateTimeOffset.FromUnixTimeMilliseconds(ms.Value).UtcDateTime.ToString("yyyy-MM-dd"); }
        catch { return null; }
    }

    [HttpGet("/blog/rss.xml")]
    public Task<IActionResult> Blog() => BuildFeedAsync("blog", "博客");

    [HttpGet("/news/rss.xml")]
    public Task<IActionResult> News() => BuildFeedAsync("news", "资讯");

    [HttpGet("/qa/rss.xml")]
    public Task<IActionResult> Qa() => BuildFeedAsync("qa", "问答");

    private async Task<IActionResult> BuildFeedAsync(string code, string channelTitle)
    {
        var systems = await SystemService.SelectListAsync(null, "orders", "asc");
        int? systemId = null;
        if (!string.IsNullOrEmpty(code))
        {
            var system = systems.FirstOrDefault(s => s.Code == code);
            if (system != null) systemId = system.SystemId;
            else return EmptyFeed(code, channelTitle);
        }
        var codeById = systems.Where(s => s.SystemId > 0 && !string.IsNullOrEmpty(s.Code))
            .GroupBy(s => s.SystemId).ToDictionary(g => g.Key, g => g.First().Code);
        var articles = await ArticleService.SelectByOffsetAsync(0, 20,
            a => a.Status == 1 && (systemId == null || a.SystemId == systemId), "ctime", "desc");

        var baseUrl = Request.Scheme + "://" + Request.Host;
        var channel = new XElement("channel",
            new XElement("title", "zheng CMS " + channelTitle),
            new XElement("link", baseUrl + (string.IsNullOrEmpty(code) ? "/" : "/" + code)),
            new XElement("description", "zheng CMS 内容站点 - " + channelTitle + " 最新文章"),
            new XElement("language", "zh-CN"),
            new XElement("lastBuildDate", DateTimeOffset.UtcNow.ToString("R")));
        foreach (var a in articles)
        {
            var sysCode = a.SystemId.HasValue && codeById.TryGetValue(a.SystemId.Value, out var c) ? c : (code ?? "blog");
            var link = baseUrl + ArticlePath(sysCode, a.ArticleId);
            var summary = string.IsNullOrWhiteSpace(a.Description) ? PlainText(a.Content) : a.Description.Trim();
            if (summary.Length > 180) summary = summary.Substring(0, 180) + "...";
            var pubDate = a.Ctime > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(a.Ctime).ToString("R") : DateTimeOffset.UtcNow.ToString("R");
            channel.Add(new XElement("item",
                new XElement("title", a.Title ?? ""),
                new XElement("link", link),
                new XElement("guid", new XAttribute("isPermaLink", "true"), link),
                new XElement("description", summary),
                new XElement("pubDate", pubDate)));
        }
        var doc = new XDocument(new XElement("rss", new XAttribute("version", "2.0"), channel));
        var xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + doc.ToString();
        return Content(xml, "application/rss+xml; charset=utf-8");
    }

    private IActionResult EmptyFeed(string code, string channelTitle)
    {
        var baseUrl = Request.Scheme + "://" + Request.Host;
        var channel = new XElement("channel",
            new XElement("title", "zheng CMS " + channelTitle),
            new XElement("link", baseUrl + (string.IsNullOrEmpty(code) ? "/" : "/" + code)),
            new XElement("description", "zheng CMS 内容站点 - " + channelTitle + " 最新文章"));
        var doc = new XDocument(new XElement("rss", new XAttribute("version", "2.0"), channel));
        return Content("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + doc.ToString(), "application/rss+xml; charset=utf-8");
    }

    private static string ArticlePath(string code, int articleId) => code switch
    {
        "news" => "/news/article/" + articleId,
        "qa" => "/qa/question/" + articleId,
        _ => "/blog/details/" + articleId
    };

    private static string PlainText(string html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        var text = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " "));
        return Regex.Replace(text, "\\s+", " ").Trim();
    }
}
