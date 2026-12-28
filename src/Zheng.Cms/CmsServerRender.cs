using System.Net;
using System.Text;
using Zheng.Data.Entities;

namespace Zheng.Cms;

/// <summary>
/// 公开站点服务端首屏渲染：按 site.html 的 DOM 结构与样式类名输出首屏 HTML，
/// 让搜索引擎与未启用脚本的客户端直接获得正文内容；浏览器脚本加载后由 SPA 接管交互与分页。
/// 所有用户可控文本均经过 HTML 编码，文章/单页正文按原 SPA 行为保留富文本 HTML。
/// </summary>
public static class CmsServerRender
{
    private static string E(string value) => WebUtility.HtmlEncode(value ?? "");

    private static string FmtTime(long? ms)
    {
        if (!ms.HasValue || ms.Value <= 0) return "";
        try { return DateTimeOffset.FromUnixTimeMilliseconds(ms.Value).ToLocalTime().ToString("yyyy-MM-dd HH:mm"); }
        catch { return ""; }
    }

    private static string ArticleUrl(string code, int articleId) => code switch
    {
        "news" => "/news/article/" + articleId,
        "qa" => "/qa/question/" + articleId,
        _ => "/blog/details/" + articleId
    };

    private static string Label(string code) => code switch
    {
        "blog" => "博客",
        "news" => "资讯",
        "qa" => "问答",
        _ => "博客"
    };

    private static string PostHtml(CmsArticle a, string code)
    {
        var url = ArticleUrl(code, a.ArticleId);
        var desc = string.IsNullOrWhiteSpace(a.Description) ? "" : $"<p>{E(a.Description)}</p>";
        return $"<div class=\"post\"><h2><a href=\"{url}\">{E(a.Title)}</a></h2>{desc}" +
               $"<div class=\"meta\"><span>作者：{E(a.Author ?? "-")}</span><span>{E(FmtTime(a.Ctime))}</span><span>阅读：{a.Readnumber}</span></div></div>";
    }

    private static string Pager(long total, int page, int rows, string path)
    {
        var pageSize = rows > 0 ? rows : 10;
        var pages = Math.Max(1, (int)Math.Ceiling(Math.Max(0, total) / (double)pageSize));
        if (pages <= 1) return "";
        var basePath = string.IsNullOrEmpty(path) ? "/" : path;
        const string linkStyle = "padding:5px 12px;border:1px solid var(--border);background:#fff;border-radius:7px;color:var(--text)";
        var prev = page <= 1
            ? "<button disabled>上一页</button>"
            : $"<a style=\"{linkStyle}\" href=\"{E(basePath)}?page={page - 1}\">上一页</a>";
        var next = page >= pages
            ? "<button disabled>下一页</button>"
            : $"<a style=\"{linkStyle}\" href=\"{E(basePath)}?page={page + 1}\">下一页</a>";
        return $"<div class=\"pager\">{prev}<span>第 {page} / {pages} 页（共 {total} 条）</span>{next}</div>";
    }

    private static string Sidebar(string code, IEnumerable<CmsCategory> categories, IEnumerable<CmsTag> tags,
        IEnumerable<CmsArticle> hotArticles = null)
    {
        var cats = new StringBuilder();
        foreach (var c in categories ?? Enumerable.Empty<CmsCategory>())
            cats.Append($"<li><a href=\"/{code}/category/{Uri.EscapeDataString(c.Alias ?? "")}\">{E(c.Name)}</a></li>");
        var tgs = new StringBuilder();
        foreach (var t in tags ?? Enumerable.Empty<CmsTag>())
            tgs.Append($"<a class=\"chip\" href=\"/{code}/tag/{Uri.EscapeDataString(t.Alias ?? "")}\">{E(t.Name)}</a>");
        var hot = new StringBuilder();
        foreach (var a in hotArticles ?? Enumerable.Empty<CmsArticle>())
            hot.Append($"<li><a href=\"{ArticleUrl(code, a.ArticleId)}\">{E(a.Title)}</a></li>");
        var catHtml = cats.Length > 0 ? cats.ToString() : "<li class=\"msg-inline\">暂无类目</li>";
        var tagHtml = tgs.Length > 0 ? tgs.ToString() : "<span class=\"msg-inline\">暂无标签</span>";
        var hotHtml = hot.Length > 0 ? hot.ToString() : "<li class=\"msg-inline\">暂无文章</li>";
        return $"<div><div class=\"card\"><div class=\"side-title\">类目</div><ul class=\"side-list\">{catHtml}</ul></div>" +
               $"<div class=\"card\"><div class=\"side-title\">标签</div><div class=\"chips\">{tagHtml}</div></div>" +
               $"<div class=\"card\"><div class=\"side-title\">热门文章</div><ul class=\"side-list\">{hotHtml}</ul></div></div>";
    }

    public static string Home(HomePageData data)
    {
        var systems = data.Systems ?? new List<CmsSystem>();
        var categories = data.Categories ?? new List<CmsCategory>();
        var tags = data.Tags ?? new List<CmsTag>();
        var cards = new StringBuilder();
        foreach (var s in systems)
        {
            var url = s.Code is "blog" or "news" or "qa" ? "/" + s.Code : "/blog";
            var chips = new StringBuilder();
            foreach (var c in categories.Where(c => c.SystemId == s.SystemId))
                chips.Append($"<a class=\"chip\" href=\"/{E(s.Code)}/category/{Uri.EscapeDataString(c.Alias ?? "")}\">{E(c.Name)}</a> ");
            var chipHtml = chips.Length > 0 ? chips.ToString() : "<span class=\"msg-inline\">暂无类目</span>";
            cards.Append($"<div class=\"system-card\"><h3><a href=\"{url}\">{E(s.Name)}</a></h3>" +
                         $"<p>{E(s.Description ?? "")}</p><div class=\"chips\">{chipHtml}</div>" +
                         $"<div style=\"margin-top:12px\"><a class=\"btn\" href=\"{url}\">进入{E(s.Name)}</a></div></div>");
        }
        var cardHtml = cards.Length > 0 ? cards.ToString() : "<div class=\"empty\">暂无系统</div>";
        var codeById = systems.Where(s => !string.IsNullOrEmpty(s.Code)).GroupBy(s => s.SystemId)
            .ToDictionary(g => g.Key, g => g.First().Code);
        var tagLinks = new StringBuilder();
        foreach (var t in tags)
        {
            var code = t.SystemId.HasValue && codeById.TryGetValue(t.SystemId.Value, out var c) ? c : "blog";
            tagLinks.Append($"<a class=\"chip\" href=\"/{code}/tag/{Uri.EscapeDataString(t.Alias ?? "")}\">{E(t.Name)}</a>");
        }
        var tagHtml = tagLinks.Length > 0 ? tagLinks.ToString() : "<span class=\"msg-inline\">暂无标签</span>";
        var latest = new StringBuilder();
        foreach (var a in data.LatestArticles ?? new List<CmsArticle>())
        {
            var code = a.SystemId.HasValue && codeById.TryGetValue(a.SystemId.Value, out var c) ? c : "blog";
            latest.Append(PostHtml(a, code));
        }
        var latestHtml = latest.Length > 0
            ? $"<div class=\"card\"><div class=\"side-title\">最新文章</div>{latest}</div>"
            : "";
        return $"<div><div class=\"card\"><h1 class=\"page-title\">zheng 内容站点</h1>" +
               $"<div class=\"sub\">博客 / 资讯 / 问答 三套内容系统，数据来自 .NET 10 CMS 模块</div>" +
               $"<div class=\"system-grid\">{cardHtml}</div></div>{latestHtml}" +
               $"<div class=\"card\"><div class=\"side-title\">全部标签</div><div class=\"chips\">{tagHtml}</div></div></div>";
    }

    public static string Channel(ChannelPageData data, string code, string path)
    {
        var heading = data.System?.Name ?? Label(code);
        var posts = new StringBuilder();
        foreach (var a in data.Articles ?? new List<CmsArticle>()) posts.Append(PostHtml(a, code));
        var postHtml = posts.Length > 0 ? posts.ToString() : "<div class=\"empty\">暂无内容</div>";
        return $"<div><div class=\"card\"><h1 class=\"page-title\">{E(heading)}</h1>" +
               $"<div class=\"sub\">{E(data.System?.Description ?? "")}</div>" +
               $"{postHtml}{Pager(data.Total, data.Page, data.Rows, path)}</div></div>" +
               Sidebar(code, data.Categories, data.Tags, data.HotArticles);
    }

    public static string Category(CategoryPageData data, string code, string alias, string path,
        IEnumerable<CmsCategory> categories, IEnumerable<CmsTag> tags)
    {
        var heading = Label(code) + " · 类目：" + (data.Category?.Name ?? alias);
        return ListPage(heading, data.System?.Description, data.Articles, data.Total, data.Page, data.Rows,
            code, path, categories, tags, data.HotArticles);
    }

    public static string Tag(TagPageData data, string code, string alias, string path,
        IEnumerable<CmsCategory> categories, IEnumerable<CmsTag> tags)
    {
        var heading = Label(code) + " · 标签：" + (data.Tag?.Name ?? alias);
        return ListPage(heading, data.System?.Description, data.Articles, data.Total, data.Page, data.Rows,
            code, path, categories, tags, data.HotArticles);
    }

    private static string ListPage(string heading, string sub, List<CmsArticle> articles, long total, int page, int rows,
        string code, string path, IEnumerable<CmsCategory> categories, IEnumerable<CmsTag> tags,
        IEnumerable<CmsArticle> hotArticles)
    {
        var posts = new StringBuilder();
        foreach (var a in articles ?? new List<CmsArticle>()) posts.Append(PostHtml(a, code));
        var postHtml = posts.Length > 0 ? posts.ToString() : "<div class=\"empty\">暂无内容</div>";
        return $"<div><div class=\"card\"><h1 class=\"page-title\">{E(heading)}</h1>" +
               $"<div class=\"sub\">{E(sub ?? "")}</div>{postHtml}{Pager(total, page, rows, path)}</div></div>" +
               Sidebar(code, categories, tags, hotArticles);
    }

    public static string Article(ArticlePageData data, string code, List<CmsCategory> categories, List<CmsTag> tags)
    {
        var a = data.Article;
        if (a == null)
            return "<div class=\"card\"><div class=\"empty\">文章不存在</div></div>";
        var comments = new StringBuilder();
        foreach (var c in data.Comments ?? new List<CmsComment>())
        {
            comments.Append($"<div class=\"comment\"><div class=\"meta\" style=\"margin-bottom:4px\">" +
                            $"<span>用户 #{c.UserId}</span><span>{E(FmtTime(c.Ctime))}</span></div>" +
                            $"<div>{E(c.Content)}</div></div>");
        }
        var commentHtml = comments.Length > 0 ? comments.ToString() : "<div class=\"msg-inline\">暂无评论</div>";
        var from = string.IsNullOrWhiteSpace(a.Fromurl) ? "" : $"<span>来源：{E(a.Fromurl)}</span>";
        var isQa = code == "qa";
        var label = isQa ? "回答问题" : "发表评论";
        var heading = isQa ? "回答" : "评论";
        var related = new StringBuilder();
        foreach (var r in data.RelatedArticles ?? new List<CmsArticle>())
            related.Append($"<li><a href=\"{ArticleUrl(code, r.ArticleId)}\">{E(r.Title)}</a></li>");
        var relatedHtml = related.Length > 0
            ? $"<div class=\"card\"><div class=\"side-title\">相关文章</div><ul class=\"side-list\">{related}</ul></div>"
            : "";
        var nav = new StringBuilder();
        if (data.PrevArticle != null)
            nav.Append($"<a class=\"btn\" href=\"{ArticleUrl(code, data.PrevArticle.ArticleId)}\">上一篇：{E(data.PrevArticle.Title)}</a> ");
        if (data.NextArticle != null)
            nav.Append($"<a class=\"btn\" href=\"{ArticleUrl(code, data.NextArticle.ArticleId)}\">下一篇：{E(data.NextArticle.Title)}</a>");
        var navHtml = nav.Length > 0
            ? $"<div class=\"card\"><div class=\"side-title\">上一篇 / 下一篇</div><div>{nav}</div></div>"
            : "";
        return $"<div><div class=\"card\"><h1 class=\"article-title\">{E(a.Title)}</h1>" +
               $"<div class=\"meta\"><span>作者：{E(a.Author ?? "-")}</span><span>{E(FmtTime(a.Ctime))}</span>" +
               $"<span>阅读：{a.Readnumber}</span>{from}</div>" +
               $"<div class=\"article-body\">{a.Content}</div></div>{navHtml}" +
               $"<div class=\"card\"><h3 style=\"margin:0 0 8px;font-size:16px\">{heading}（{(data.Comments ?? new List<CmsComment>()).Count}）</h3>" +
               $"{commentHtml}<form class=\"comment-form\" id=\"commentForm\" style=\"margin-top:14px\">" +
               $"<textarea name=\"content\" placeholder=\"写下你的{(isQa ? "回答" : "评论")}...\" required></textarea>" +
               $"<div style=\"margin-top:10px\"><button class=\"btn\" type=\"submit\">{label}</button> " +
               $"<span class=\"msg-inline\" id=\"commentMsg\"></span></div></form></div>{relatedHtml}</div>" +
               Sidebar(code, categories, tags, data.HotArticles);
    }

    public static string Page(CmsPage page)
    {
        if (page == null) return "<div class=\"card\"><div class=\"empty\">页面不存在</div></div>";
        return $"<div class=\"card\"><h1 class=\"page-title\">{E(page.Title)}</h1>" +
               $"<div class=\"sub\">{E(page.Description ?? "")}</div>" +
               $"<div class=\"article-body\">{page.Content}</div></div>";
    }

    public static string Search(SearchPageData data, List<CmsSystem> systems, string path)
    {
        var codeById = (systems ?? new List<CmsSystem>()).Where(s => !string.IsNullOrEmpty(s.Code))
            .GroupBy(s => s.SystemId).ToDictionary(g => g.Key, g => g.First().Code);
        var posts = new StringBuilder();
        foreach (var a in data.Articles ?? new List<CmsArticle>())
        {
            var code = a.SystemId.HasValue && codeById.TryGetValue(a.SystemId.Value, out var c) ? c : "blog";
            posts.Append(PostHtml(a, code));
        }
        var postHtml = posts.Length > 0 ? posts.ToString() : "<div class=\"empty\">没有找到相关文章</div>";
        return $"<div><div class=\"card\"><h1 class=\"page-title\">搜索：{E(data.Keyword)}</h1>" +
               $"<div class=\"sub\">共 {data.Total} 条结果</div>{postHtml}{Pager(data.Total, data.Page, data.Rows, path)}</div></div>";
    }

    public static string Topics(TopicListPageData data, string path)
    {
        var items = new StringBuilder();
        foreach (var t in data.Topics ?? new List<CmsTopic>())
        {
            items.Append($"<div class=\"post\"><h2><a href=\"/topic/{t.TopicId}\">{E(t.Title)}</a></h2>" +
                         $"<p>{E(t.Description ?? "")}</p><div class=\"meta\"><span>{E(FmtTime(t.Ctime))}</span></div></div>");
        }
        var itemHtml = items.Length > 0 ? items.ToString() : "<div class=\"empty\">暂无专题</div>";
        return $"<div class=\"card\"><h1 class=\"page-title\">专题</h1><div class=\"sub\">共 {data.Total} 个专题</div>" +
               $"{itemHtml}{Pager(data.Total, data.Page, data.Rows, path)}</div>";
    }

    public static string Topic(CmsTopic topic)
    {
        if (topic == null) return "<div class=\"card\"><div class=\"empty\">专题不存在</div></div>";
        var url = string.IsNullOrWhiteSpace(topic.Url)
            ? ""
            : $"<p style=\"margin-top:16px\"><a class=\"btn\" href=\"{E(topic.Url)}\" target=\"_blank\">查看专题链接</a></p>";
        return $"<div class=\"card\"><h1 class=\"page-title\">{E(topic.Title)}</h1>" +
               $"<div class=\"sub\">{E(FmtTime(topic.Ctime))}</div>" +
               $"<div class=\"article-body\">{E(topic.Description ?? "")}</div>{url}</div>";
    }
}
