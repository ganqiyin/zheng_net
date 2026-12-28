using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Zheng.Tests;

/// <summary>
/// 使用独立临时 SQLite 数据库的端到端测试宿主，验证真实 HTTP 管线、认证、内容协商与模块接口。
/// </summary>
public class ZhengWebFactory : WebApplicationFactory<Program>
{
    private readonly IDictionary<string, string> _overrides;

    public string DbPath { get; } = Path.Combine(Path.GetTempPath(), $"zheng-it-{Guid.NewGuid():N}.db");

    public ZhengWebFactory() : this(null)
    {
    }

    internal ZhengWebFactory(IDictionary<string, string> overrides)
    {
        _overrides = overrides;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var settings = new Dictionary<string, string>
        {
            ["Database:Provider"] = "Sqlite",
            ["ConnectionStrings:Default"] = $"Data Source={DbPath};Pooling=False",
            ["Zheng:Upms:SessionStore"] = "Memory",
            ["Zheng:Message:AccessKey"] = "1"
        };
        if (_overrides != null)
        {
            foreach (var pair in _overrides) settings[pair.Key] = pair.Value;
        }
        builder.UseEnvironment("Production");
        foreach (var pair in settings) builder.UseSetting(pair.Key, pair.Value);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); } catch { /* 忽略连接池清理失败 */ }
        foreach (var suffix in new[] { "", "-shm", "-wal" })
        {
            try { File.Delete(DbPath + suffix); } catch { /* 忽略临时文件清理失败 */ }
        }
    }
}

public class IntegrationTests : IClassFixture<ZhengWebFactory>
{
    private readonly ZhengWebFactory _factory;

    public IntegrationTests(ZhengWebFactory factory) => _factory = factory;

    private HttpClient NewClient()
        => _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    [Fact]
    public async Task Rss_Feed_Returns_Published_Articles()
    {
        using var client = NewClient();
        var all = await client.GetAsync("/rss.xml");
        Assert.Equal(HttpStatusCode.OK, all.StatusCode);
        Assert.Contains("application/rss+xml", all.Content.Headers.ContentType.ToString());
        var allXml = await all.Content.ReadAsStringAsync();
        Assert.Contains("<rss version=\"2.0\">", allXml);
        Assert.Contains("<item>", allXml);
        Assert.Contains("zheng CMS", allXml);

        var blog = await client.GetAsync("/blog/rss.xml");
        Assert.Equal(HttpStatusCode.OK, blog.StatusCode);
        var blogXml = await blog.Content.ReadAsStringAsync();
        Assert.Contains("/blog/details/", blogXml);
        Assert.DoesNotContain("/news/article/", blogXml);
    }

    [Fact]
    public async Task Sitemap_And_Robots_Return_Expected_Content()
    {
        using var client = NewClient();
        var sitemap = await client.GetAsync("/sitemap.xml");
        Assert.Equal(HttpStatusCode.OK, sitemap.StatusCode);
        Assert.Contains("application/xml", sitemap.Content.Headers.ContentType.ToString());
        var xml = await sitemap.Content.ReadAsStringAsync();
        Assert.Contains("http://www.sitemaps.org/schemas/sitemap/0.9", xml);
        Assert.Contains("/blog/category/", xml);
        Assert.Contains("/blog/details/", xml);
        Assert.Contains("/page/", xml);
        Assert.Contains("/topic/", xml);
        Assert.Contains("<lastmod>20", xml);

        var robots = await client.GetAsync("/robots.txt");
        Assert.Equal(HttpStatusCode.OK, robots.StatusCode);
        var text = await robots.Content.ReadAsStringAsync();
        Assert.Contains("User-agent: *", text);
        Assert.Contains("Disallow: /manage/", text);
        Assert.Contains("Sitemap:", text);
        Assert.Contains("/sitemap.xml", text);
    }

    [Fact]
    public async Task Article_Detail_Increments_Read_Number()
    {
        using var client = NewClient();
        var first = await ReadJsonAsync(await client.GetAsync("/blog/details/20?format=json"));
        var before = first.GetProperty("article").GetProperty("readnumber").GetInt32();
        var second = await ReadJsonAsync(await client.GetAsync("/blog/details/20?format=json"));
        var after = second.GetProperty("article").GetProperty("readnumber").GetInt32();
        Assert.Equal(before + 1, after);
        // 评论总数与最新 50 条评论
        Assert.True(second.GetProperty("commentTotal").GetInt32() >= second.GetProperty("comments").GetArrayLength());

        // 相关文章：同系统已发布文章，排除当前文章
        var news = await ReadJsonAsync(await client.GetAsync("/news/article/3?format=json"));
        var related = news.GetProperty("relatedArticles");
        Assert.True(related.GetArrayLength() > 0);
        foreach (var item in related.EnumerateArray())
        {
            Assert.NotEqual(3, item.GetProperty("articleId").GetInt32());
            Assert.Equal(1, item.GetProperty("systemId").GetInt32());
            Assert.Equal(1, item.GetProperty("status").GetInt32());
        }

        // 上一篇/下一篇：同系统已发布文章按 ctime 升序相邻（文章 8 前后分别为文章 5 与文章 9）
        var news8 = await ReadJsonAsync(await client.GetAsync("/news/article/8?format=json"));
        Assert.Equal(5, news8.GetProperty("prevArticle").GetProperty("articleId").GetInt32());
        Assert.Equal(9, news8.GetProperty("nextArticle").GetProperty("articleId").GetInt32());
    }

    [Fact]
    public async Task Admin_Article_Relations_Sync_Category_And_Tag()
    {
        using var client = await LoginAdminAsync();

        var options = await ReadJsonAsync(await client.GetAsync("/manage/article/relations/0"));
        Assert.True(options.GetProperty("categories").GetArrayLength() > 0);
        Assert.True(options.GetProperty("tags").GetArrayLength() > 0);
        Assert.Equal(0, options.GetProperty("categoryIds").GetArrayLength());

        var create = await client.PostAsync("/manage/article/create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["title"] = "关联测试文章",
            ["systemId"] = "3",
            ["status"] = "1",
            ["content"] = "关联测试正文",
            ["categoryIds"] = "9",
            ["tagIds"] = "5",
            ["syncRelations"] = "1"
        }));
        Assert.Equal(1, (await ReadJsonAsync(create)).GetProperty("code").GetInt32());

        var list = await ReadJsonAsync(await client.GetAsync("/manage/article/list?limit=10&search=" + Uri.EscapeDataString("关联测试文章")));
        var articleId = list.GetProperty("rows")[0].GetProperty("articleId").GetInt32();

        var relations = await ReadJsonAsync(await client.GetAsync($"/manage/article/relations/{articleId}"));
        Assert.Contains(9, relations.GetProperty("categoryIds").EnumerateArray().Select(x => x.GetInt32()));
        Assert.Contains(5, relations.GetProperty("tagIds").EnumerateArray().Select(x => x.GetInt32()));

        var byCategory = await ReadJsonAsync(await client.GetAsync("/blog/category/technic?format=json"));
        Assert.Contains(byCategory.GetProperty("articles").EnumerateArray(), a => a.GetProperty("title").GetString() == "关联测试文章");
        var byTag = await ReadJsonAsync(await client.GetAsync("/blog/tag/java?format=json"));
        Assert.Contains(byTag.GetProperty("articles").EnumerateArray(), a => a.GetProperty("title").GetString() == "关联测试文章");

        // 更新时清空标签、保留类目
        var update = await client.PostAsync($"/manage/article/update/{articleId}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["title"] = "关联测试文章",
            ["categoryIds"] = "9",
            ["syncRelations"] = "1"
        }));
        Assert.Equal(1, (await ReadJsonAsync(update)).GetProperty("code").GetInt32());
        var updated = await ReadJsonAsync(await client.GetAsync($"/manage/article/relations/{articleId}"));
        Assert.Contains(9, updated.GetProperty("categoryIds").EnumerateArray().Select(x => x.GetInt32()));
        Assert.Equal(0, updated.GetProperty("tagIds").GetArrayLength());

        // 删除文章同时清理关联，前台类目页不再出现
        var deleted = await ReadJsonAsync(await client.GetAsync($"/manage/article/delete/{articleId}"));
        Assert.Equal(1, deleted.GetProperty("code").GetInt32());
        var afterDelete = await ReadJsonAsync(await client.GetAsync("/blog/category/technic?format=json"));
        Assert.DoesNotContain(afterDelete.GetProperty("articles").EnumerateArray(), a => a.GetProperty("title").GetString() == "关联测试文章");
    }

    [Fact]
    public async Task Public_Comment_Validates_Content_And_Blocks_Duplicate()
    {
        using var client = NewClient();
        var empty = await ReadJsonAsync(await client.PostAsync("/blog/comment/20",
            new FormUrlEncodedContent(new Dictionary<string, string>())));
        Assert.Equal(20002, empty.GetProperty("code").GetInt32());

        var tooLong = await ReadJsonAsync(await client.PostAsync("/blog/comment/20",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["content"] = new string('a', 1001) })));
        Assert.Equal(20002, tooLong.GetProperty("code").GetInt32());

        var content = "评论校验测试 " + Guid.NewGuid().ToString("N");
        var first = await ReadJsonAsync(await client.PostAsync("/blog/comment/20",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["content"] = content })));
        Assert.Equal(1, first.GetProperty("code").GetInt32());

        var second = await ReadJsonAsync(await client.PostAsync("/blog/comment/20",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["content"] = content })));
        Assert.Equal(0, second.GetProperty("code").GetInt32());
        Assert.Equal("请勿重复提交评论", second.GetProperty("data").GetString());
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    private static HttpRequestMessage Ajax(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
        return request;
    }

    private async Task<HttpClient> LoginAdminAsync()
    {
        var client = NewClient();
        using var login = new HttpRequestMessage(HttpMethod.Post, "/sso/login")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["username"] = "admin",
                ["password"] = "123456"
            })
        };
        login.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
        var res = await client.SendAsync(login);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await ReadJsonAsync(res);
        Assert.Equal(1, json.GetProperty("code").GetInt32());
        return client;
    }

    [Fact]
    public async Task Health_And_Public_Cms_Json_And_Html_Negotiation()
    {
        var client = NewClient();

        var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        var healthJson = await ReadJsonAsync(health);
        Assert.Equal("ok", healthJson.GetProperty("status").GetString());
        Assert.Equal(".NET 10", healthJson.GetProperty("framework").GetString());
        Assert.Equal("ok", healthJson.GetProperty("database").GetString());
        Assert.Equal("Sqlite", healthJson.GetProperty("provider").GetString());
        Assert.False(string.IsNullOrEmpty(healthJson.GetProperty("version").GetString()));
        Assert.True(healthJson.GetProperty("uptimeSeconds").GetInt64() >= 0);

        using var jsonReq = new HttpRequestMessage(HttpMethod.Get, "/blog?page=1");
        jsonReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var jsonRes = await client.SendAsync(jsonReq);
        Assert.Equal(HttpStatusCode.OK, jsonRes.StatusCode);
        Assert.Contains("application/json", jsonRes.Content.Headers.ContentType.ToString());
        var blog = await ReadJsonAsync(jsonRes);
        Assert.Equal("博客", blog.GetProperty("system").GetProperty("name").GetString());
        Assert.True(blog.GetProperty("total").GetInt32() > 0);
        Assert.True(blog.GetProperty("articles").GetArrayLength() > 0);
        Assert.True(blog.GetProperty("hotArticles").GetArrayLength() > 0);

        using var htmlReq = new HttpRequestMessage(HttpMethod.Get, "/");
        htmlReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        var htmlRes = await client.SendAsync(htmlReq);
        Assert.Equal(HttpStatusCode.OK, htmlRes.StatusCode);
        Assert.Contains("text/html", htmlRes.Content.Headers.ContentType.ToString());
        var html = await htmlRes.Content.ReadAsStringAsync();
        Assert.Contains("zheng CMS", html);
        Assert.Contains("id=\"app\"", html);
        Assert.Contains("<title>首页 - zheng CMS</title>", html);
        Assert.Contains("<meta name=\"description\"", html);
        Assert.Contains("rel=\"canonical\"", html);

        // 详情页按路径注入标题与描述；不存在的文章回退到栏目默认标题
        using var detailReq = new HttpRequestMessage(HttpMethod.Get, "/blog/details/999999");
        detailReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        var detailRes = await client.SendAsync(detailReq);
        Assert.Equal(HttpStatusCode.OK, detailRes.StatusCode);
        var detailHtml = await detailRes.Content.ReadAsStringAsync();
        Assert.Contains("<title>博客详情 - zheng CMS</title>", detailHtml);
        Assert.Contains("/blog/details/999999", detailHtml);

        // 浏览器 Accept 下仍可通过 ?format=json 强制返回 JSON
        using var forcedReq = new HttpRequestMessage(HttpMethod.Get, "/blog?format=json");
        forcedReq.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        var forcedRes = await client.SendAsync(forcedReq);
        Assert.Contains("application/json", forcedRes.Content.Headers.ContentType.ToString());
        var forced = await ReadJsonAsync(forcedRes);
        Assert.Equal("博客", forced.GetProperty("system").GetProperty("name").GetString());

        // 频道首页、类目、标签与搜索页按数据库记录生成动态标题与描述
        async Task<string> HtmlAsync(string url)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
            var res = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            return await res.Content.ReadAsStringAsync();
        }
        var categoryHtml = await HtmlAsync("/blog/category/technic");
        Assert.Contains("<title>技术 - zheng CMS</title>", categoryHtml);
        Assert.Contains("zheng CMS 博客分类：技术 - 技术博文", categoryHtml);
        var tagHtml = await HtmlAsync("/blog/tag/java");
        Assert.Contains("<title>java - zheng CMS</title>", tagHtml);
        Assert.Contains("zheng CMS 博客标签：java - java标签", tagHtml);
        var newsHtml = await HtmlAsync("/news");
        Assert.Contains("<title>资讯 - zheng CMS</title>", newsHtml);
        Assert.Contains("zheng CMS 资讯频道", newsHtml);
        // 侧栏热门文章按阅读数降序展示（种子数据中资讯系统阅读数最高的是“日本从地球消失...”）
        Assert.Contains("热门文章", newsHtml);
        Assert.Contains("日本从地球消失", newsHtml);
        Assert.Contains("/news/article/8", newsHtml);
        var searchHtml = await HtmlAsync("/search/java");
        Assert.Contains("<title>搜索：java - zheng CMS</title>", searchHtml);
        Assert.Contains("zheng CMS 搜索：java", searchHtml);
        // 搜索同时匹配文章描述：关键词“地震”命中描述“日本从地震中消失”
        var descSearchHtml = await HtmlAsync("/search/" + Uri.EscapeDataString("地震"));
        Assert.Contains("日本从地球消失", descSearchHtml);
        Assert.Contains("共 1 条结果", descSearchHtml);

        // 服务端首屏渲染：未执行脚本时 HTML 已包含首页卡片、文章列表、详情正文与评论表单
        Assert.Contains("zheng 内容站点", html);
        Assert.Contains("system-card", html);
        Assert.Contains("href=\"/blog\"", html);
        Assert.Contains("最新文章", html);
        Assert.Contains("java开发笔记", html);
        var blogHtml = await HtmlAsync("/blog");
        Assert.Contains("java开发笔记", blogHtml);
        Assert.Contains("阅读：", blogHtml);
        Assert.Contains("类目", blogHtml);
        Assert.Contains("标签", blogHtml);
        var articleHtml = await HtmlAsync("/blog/details/3");
        Assert.Contains("<title>中国经济标题1 - zheng CMS</title>", articleHtml);
        Assert.Contains("中国经济标题1", articleHtml);
        Assert.Contains("资讯内容", articleHtml);
        Assert.Contains("id=\"commentForm\"", articleHtml);
        Assert.Contains("相关文章", articleHtml);
        Assert.Contains("/blog/details/20", articleHtml);
        var newsDetailHtml = await HtmlAsync("/news/article/8");
        Assert.Contains("上一篇 / 下一篇", newsDetailHtml);
        Assert.Contains("上一篇：", newsDetailHtml);
        Assert.Contains("下一篇：", newsDetailHtml);
        Assert.Contains("/news/article/5", newsDetailHtml);
        Assert.Contains("/news/article/9", newsDetailHtml);
        Assert.DoesNotContain("加载中...", articleHtml);
        Assert.Contains("java开发笔记", searchHtml);
        Assert.Contains("共 1 条结果", searchHtml);
        Assert.Contains("类目：技术", categoryHtml);
        Assert.Contains("标签：java", tagHtml);
    }

    [Fact]
    public async Task OpenApi_Document_And_Viewer_Available()
    {
        var client = NewClient();

        var docRes = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, docRes.StatusCode);
        Assert.Contains("application/json", docRes.Content.Headers.ContentType.ToString());
        var doc = await ReadJsonAsync(docRes);
        Assert.StartsWith("3.", doc.GetProperty("openapi").GetString());
        Assert.Equal("zheng .NET 10 API", doc.GetProperty("info").GetProperty("title").GetString());

        var paths = doc.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/blog", out _));
        Assert.True(paths.TryGetProperty("/manage/user/list", out _));
        Assert.True(paths.TryGetProperty("/message/publish", out _));

        var viewer = await client.GetAsync("/openapi.html");
        Assert.Equal(HttpStatusCode.OK, viewer.StatusCode);
        Assert.Contains("OpenAPI", await viewer.Content.ReadAsStringAsync());

        var swagger = await client.GetAsync("/swagger");
        Assert.Equal(HttpStatusCode.Redirect, swagger.StatusCode);
        Assert.Equal("/openapi.html", swagger.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Sso_Login_Post_Is_Rate_Limited_Per_Ip()
    {
        using var factory = new ZhengWebFactory(new Dictionary<string, string>
        {
            ["Zheng:Security:LoginPermitLimit"] = "2",
            ["Zheng:Security:LoginRateLimitWindowSeconds"] = "60",
            ["Zheng:Security:CommentPermitLimit"] = "2",
            ["Zheng:Security:CommentRateLimitWindowSeconds"] = "60"
        });
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        HttpRequestMessage NewLogin()
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/sso/login")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["username"] = "admin",
                    ["password"] = "123456"
                })
            };
            req.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
            return req;
        }

        for (var i = 0; i < 2; i++)
        {
            using var allowed = NewLogin();
            var res = await client.SendAsync(allowed);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        }

        using var limited = NewLogin();
        var limitedRes = await client.SendAsync(limited);
        Assert.Equal((HttpStatusCode)429, limitedRes.StatusCode);
        var json = await ReadJsonAsync(limitedRes);
        Assert.Equal(429, json.GetProperty("code").GetInt32());
        Assert.Equal("too many login attempts", json.GetProperty("message").GetString());

        // 评论提交限流：同一 IP 前 2 条成功，第 3 条返回 429
        for (var i = 0; i < 2; i++)
        {
            using var allowedComment = new HttpRequestMessage(HttpMethod.Post, "/blog/comment/20")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["content"] = $"限流测试评论 {i} " + Guid.NewGuid().ToString("N")
                })
            };
            var res = await client.SendAsync(allowedComment);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            var okJson = await ReadJsonAsync(res);
            Assert.Equal(1, okJson.GetProperty("code").GetInt32());
        }
        using var limitedComment = new HttpRequestMessage(HttpMethod.Post, "/blog/comment/20")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["content"] = "限流测试评论 " + Guid.NewGuid().ToString("N")
            })
        };
        var limitedCommentRes = await client.SendAsync(limitedComment);
        Assert.Equal((HttpStatusCode)429, limitedCommentRes.StatusCode);
        var commentJson = await ReadJsonAsync(limitedCommentRes);
        Assert.Equal(429, commentJson.GetProperty("code").GetInt32());
        Assert.Equal("too many comment submissions", commentJson.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Admin_Login_And_Protected_Api_Work_EndToEnd()
    {
        var anonymous = NewClient();
        using var deniedReq = Ajax(HttpMethod.Get, "/manage/user/list?offset=0&limit=1");
        var denied = await anonymous.SendAsync(deniedReq);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        var deniedJson = await ReadJsonAsync(denied);
        Assert.Equal(401, deniedJson.GetProperty("code").GetInt32());

        var client = await LoginAdminAsync();
        using var listReq = Ajax(HttpMethod.Get, "/manage/user/list?offset=0&limit=1");
        var listRes = await client.SendAsync(listReq);
        Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);
        var list = await ReadJsonAsync(listRes);
        Assert.True(list.GetProperty("total").GetInt32() >= 2);
        var adminRow = list.GetProperty("rows")[0];
        Assert.Equal("admin", adminRow.GetProperty("username").GetString());
        // 用户列表不应暴露密码哈希与盐值
        Assert.False(adminRow.TryGetProperty("password", out _));
        Assert.False(adminRow.TryGetProperty("salt", out _));

        // 分页参数保护：负 offset 归零、超大 limit 截断为 1000，接口正常返回
        using var cappedReq = Ajax(HttpMethod.Get, "/manage/user/list?offset=-5&limit=99999");
        var cappedRes = await client.SendAsync(cappedReq);
        Assert.Equal(HttpStatusCode.OK, cappedRes.StatusCode);
        var capped = await ReadJsonAsync(cappedRes);
        Assert.True(capped.GetProperty("total").GetInt32() >= 2);
        Assert.True(capped.GetProperty("rows").GetArrayLength() >= 2);

        // 管理页面路径返回内置 SPA HTML
        var index = await client.GetAsync("/manage/menu/index");
        Assert.Equal(HttpStatusCode.OK, index.StatusCode);
        Assert.Contains("管理后台", await index.Content.ReadAsStringAsync());

        // 登录操作写入 upms_log，可在操作日志接口检索
        using var logReq = Ajax(HttpMethod.Get, "/manage/log/list?search=" + Uri.EscapeDataString("登录成功") + "&limit=5");
        var logRes = await client.SendAsync(logReq);
        Assert.Equal(HttpStatusCode.OK, logRes.StatusCode);
        var logs = await ReadJsonAsync(logRes);
        Assert.True(logs.GetProperty("total").GetInt32() >= 1);
        Assert.Contains("登录成功", logs.GetProperty("rows")[0].GetProperty("description").GetString());
    }

    [Fact]
    public async Task Ucenter_Signup_And_Signin_Validate_Credentials()
    {
        using var client = NewClient();
        var nickname = "uc" + Guid.NewGuid().ToString("N").Substring(0, 8);
        var signup = await ReadJsonAsync(await client.PostAsync("/signup",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["nickname"] = nickname, ["password"] = "pass123" })));
        Assert.Equal(1, signup.GetProperty("code").GetInt32());
        var userId = signup.GetProperty("data").GetInt32();
        Assert.True(userId > 0);

        // 重复昵称与过短密码校验
        var duplicate = await ReadJsonAsync(await client.PostAsync("/signup",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["nickname"] = nickname, ["password"] = "pass123" })));
        Assert.Equal(0, duplicate.GetProperty("code").GetInt32());
        Assert.Equal("昵称已存在！", duplicate.GetProperty("data").GetString());
        var shortPwd = await ReadJsonAsync(await client.PostAsync("/signup",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["nickname"] = nickname + "x", ["password"] = "123" })));
        Assert.Equal(0, shortPwd.GetProperty("code").GetInt32());

        // 登录校验：正确凭证、错误密码、不存在帐号
        var ok = await ReadJsonAsync(await client.PostAsync("/signin",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["nickname"] = nickname, ["password"] = "pass123" })));
        Assert.Equal(1, ok.GetProperty("code").GetInt32());
        Assert.Equal(userId, ok.GetProperty("data").GetInt32());
        var wrong = await ReadJsonAsync(await client.PostAsync("/signin",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["nickname"] = nickname, ["password"] = "wrong" })));
        Assert.Equal(0, wrong.GetProperty("code").GetInt32());
        Assert.Equal("密码错误！", wrong.GetProperty("data").GetString());
        var missing = await ReadJsonAsync(await client.PostAsync("/signin",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["nickname"] = nickname + "_none", ["password"] = "pass123" })));
        Assert.Equal(0, missing.GetProperty("code").GetInt32());
        Assert.Equal("帐号不存在！", missing.GetProperty("data").GetString());

        // 空表单保持原桩实现兼容
        var stub = await ReadJsonAsync(await client.PostAsync("/signin", new FormUrlEncodedContent(new Dictionary<string, string>())));
        Assert.Equal(1, stub.GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task Message_Publish_Requires_AccessKey()
    {
        var client = NewClient();

        using var noKeyReq = new HttpRequestMessage(HttpMethod.Post, "/message/publish")
        {
            Content = new StringContent("{\"type\":\"broadcast\",\"namespace\":\"/\",\"payload\":{\"msg\":\"hi\"}}",
                Encoding.UTF8, "application/json")
        };
        var noKeyRes = await client.SendAsync(noKeyReq);
        var noKey = await ReadJsonAsync(noKeyRes);
        Assert.Equal(401, noKey.GetProperty("code").GetInt32());
        Assert.Equal("unauthorized", noKey.GetProperty("message").GetString());

        using var okReq = new HttpRequestMessage(HttpMethod.Post, "/message/publish")
        {
            Content = new StringContent(
                "{\"type\":\"broadcast\",\"namespace\":\"/\",\"accessKey\":\"1\",\"payload\":{\"msg\":\"hi\"}}",
                Encoding.UTF8, "application/json")
        };
        var okRes = await client.SendAsync(okReq);
        var ok = await ReadJsonAsync(okRes);
        Assert.Equal(1, ok.GetProperty("code").GetInt32());
        Assert.Equal("success", ok.GetProperty("message").GetString());

        // 浏览器演示页与 JS SDK 静态资源可访问
        var demo = await client.GetAsync("/message-demo.html");
        Assert.Equal(HttpStatusCode.OK, demo.StatusCode);
        Assert.Contains("ZhengMessageClient", await demo.Content.ReadAsStringAsync());
        var sdk = await client.GetAsync("/js/zheng-message.js");
        Assert.Equal(HttpStatusCode.OK, sdk.StatusCode);
        Assert.Contains("ZhengMessageClient", await sdk.Content.ReadAsStringAsync());
        var lib = await client.GetAsync("/js/signalr.min.js");
        Assert.Equal(HttpStatusCode.OK, lib.StatusCode);
    }

    [Fact]
    public async Task Message_History_Requires_AccessKey_And_Returns_Recent_Messages()
    {
        var client = NewClient();

        var unauthorizedRes = await client.GetAsync("/message/history");
        var unauthorized = await ReadJsonAsync(unauthorizedRes);
        Assert.Equal(401, unauthorized.GetProperty("code").GetInt32());
        Assert.Equal("unauthorized", unauthorized.GetProperty("message").GetString());

        using (var first = new HttpRequestMessage(HttpMethod.Post, "/message/publish")
        {
            Content = new StringContent(
                "{\"type\":\"broadcast\",\"namespace\":\"/\",\"accessKey\":\"1\",\"payload\":{\"msg\":\"history-1\"}}",
                Encoding.UTF8, "application/json")
        })
        {
            var res = await client.SendAsync(first);
            Assert.Equal(1, (await ReadJsonAsync(res)).GetProperty("code").GetInt32());
        }

        using (var second = new HttpRequestMessage(HttpMethod.Post, "/message/publish")
        {
            Content = new StringContent(
                "{\"type\":\"topics\",\"namespace\":\"/\",\"accessKey\":\"1\",\"topics\":[\"news\"],\"payload\":{\"msg\":\"history-2\"}}",
                Encoding.UTF8, "application/json")
        })
        {
            var res = await client.SendAsync(second);
            Assert.Equal(1, (await ReadJsonAsync(res)).GetProperty("code").GetInt32());
        }

        var historyRes = await client.GetAsync("/message/history?limit=10&accessKey=1");
        var history = await ReadJsonAsync(historyRes);
        Assert.Equal(1, history.GetProperty("code").GetInt32());
        var items = history.GetProperty("data").EnumerateArray().ToList();
        Assert.True(items.Count >= 2);
        Assert.Equal("history-2", items[0].GetProperty("payload").GetProperty("msg").GetString());
        Assert.Equal("topics", items[0].GetProperty("type").GetString());
        Assert.Contains("news", items[0].GetProperty("topics").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains(items, x => x.GetProperty("payload").GetProperty("msg").GetString() == "history-1");
    }

    [Fact]
    public async Task Cms_Menu_Up_Swaps_Sibling_Order_Via_Api()
    {
        var client = await LoginAdminAsync();
        using var beforeReq = Ajax(HttpMethod.Get, "/manage/menu/list?offset=0&limit=1000&sort=orders&order=asc");
        var beforeRes = await client.SendAsync(beforeReq);
        var before = await ReadJsonAsync(beforeRes);
        var rows = before.GetProperty("rows").EnumerateArray().ToList();
        // 找到同一上级下 orders 第二小的菜单，调用上移
        var siblings = rows
            .Where(r => r.TryGetProperty("pid", out var pid) && pid.ValueKind == JsonValueKind.Null)
            .OrderBy(r => r.GetProperty("orders").GetInt64())
            .ToList();
        Assert.True(siblings.Count >= 2);
        var second = siblings[1];
        var secondId = second.GetProperty("menuId").GetInt32();
        var firstOrders = siblings[0].GetProperty("orders").GetInt64();

        using var upReq = Ajax(HttpMethod.Get, $"/manage/menu/up/{secondId}");
        var upRes = await client.SendAsync(upReq);
        var up = await ReadJsonAsync(upRes);
        Assert.Equal(1, up.GetProperty("code").GetInt32());

        using var afterReq = Ajax(HttpMethod.Get, "/manage/menu/list?offset=0&limit=1000&sort=orders&order=asc");
        var afterRes = await client.SendAsync(afterReq);
        var after = await ReadJsonAsync(afterRes);
        var moved = after.GetProperty("rows").EnumerateArray()
            .Single(r => r.GetProperty("menuId").GetInt32() == secondId);
        Assert.Equal(firstOrders, moved.GetProperty("orders").GetInt64());

        // 恢复原顺序，避免影响其他测试
        using var downReq = Ajax(HttpMethod.Get, $"/manage/menu/down/{secondId}");
        await client.SendAsync(downReq);
    }

    [Fact]
    public async Task Oss_Policy_And_Pay_Unconfigured_Branches()
    {
        var client = NewClient();

        var policyRes = await client.GetAsync("/aliyun/oss/policy");
        Assert.Equal(HttpStatusCode.OK, policyRes.StatusCode);
        var policy = await ReadJsonAsync(policyRes);
        Assert.True(policy.TryGetProperty("policy", out _));
        Assert.True(policy.TryGetProperty("signature", out _));
        Assert.True(policy.TryGetProperty("action", out _));

        var payRes = await client.GetAsync("/alipay/pay/pc");
        var pay = await ReadJsonAsync(payRes);
        Assert.Equal(0, pay.GetProperty("code").GetInt32());
        Assert.Equal("alipay not configured", pay.GetProperty("data").GetString());

        var downloadRes = await client.GetAsync("/aliyun/oss/download?key=a.txt");
        var download = await ReadJsonAsync(downloadRes);
        Assert.Equal(0, download.GetProperty("code").GetInt32());
        Assert.Equal("aliyun oss not configured", download.GetProperty("data").GetString());
    }
}
