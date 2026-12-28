using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using Zheng.Common;
using Zheng.Data;
using Zheng.Upms;
using Zheng.Cms;
using Zheng.Ucenter;
using Zheng.Pay;
using Zheng.Oss;
using Zheng.Platform.Api;
using Zheng.Platform.Demo;
using Zheng.Platform.Message;
using Zheng.Platform.Wechat;
using Zheng.Message.Sdk;

var builder = WebApplication.CreateBuilder(args);

var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
var connectionString = builder.Configuration.GetConnectionString("Default") ?? "Data Source=zheng.db";

builder.Services.AddDbContext<ZhengDbContext>(options =>
{
    if (string.Equals(provider, "MySql", StringComparison.OrdinalIgnoreCase))
        options.UseMySQL(connectionString);
    else
        options.UseSqlite(connectionString);
});

// 控制器（跨模块程序集发现）+ JSON 配置（保持原项目 camelCase 输出与中文不转义）
builder.Services.AddControllers(options =>
    {
        options.Filters.Add<UpmsLogActionFilter>();
    })
    .AddApplicationPart(typeof(UpmsUserController).Assembly)
    .AddApplicationPart(typeof(CmsArticleService).Assembly)
    .AddApplicationPart(typeof(SignController).Assembly)
    .AddApplicationPart(typeof(AlipayController).Assembly)
    .AddApplicationPart(typeof(AliyunOssController).Assembly)
    .AddApplicationPart(typeof(ApiService).Assembly)
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
    });

builder.Services.AddSignalR();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "zheng .NET 10 API",
        Version = "v1",
        Description = "zheng 项目 .NET 10 移植版接口文档（UPMS / CMS / UCENTER / PAY / OSS / MESSAGE / API / WECHAT）"
    });
    options.OperationFilter<ApiOperationSummaryFilter>();
});

// UPMS 模块服务
// 会话/SSO code 存储：默认内存实现；Zheng:Upms:SessionStore=Redis 时切换 Redis（对应原 UpmsSessionDao）
var sessionStoreMode = builder.Configuration["Zheng:Upms:SessionStore"] ?? "Memory";
var keyPrefix = builder.Configuration["Zheng:Upms:SessionKeyPrefix"] ?? "zheng:upms:";
StackExchange.Redis.IConnectionMultiplexer redisMultiplexer = null;
if (string.Equals(sessionStoreMode, "Redis", StringComparison.OrdinalIgnoreCase))
{
    var redisConnectionString = builder.Configuration.GetConnectionString("Redis") ?? "127.0.0.1:6379";
    var redis = StackExchange.Redis.ConnectionMultiplexer.Connect(redisConnectionString);
    redisMultiplexer = redis;
    builder.Services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(redis);
    builder.Services.AddSingleton<IUpmsSessionStore>(new RedisUpmsSessionStore(redis, keyPrefix));
}
else
{
    builder.Services.AddSingleton<IUpmsSessionStore, UpmsSessionStore>();
}
var permissionCacheSeconds = 60;
if (int.TryParse(builder.Configuration["Zheng:Upms:PermissionCacheSeconds"], out var configuredCacheSeconds))
    permissionCacheSeconds = configuredCacheSeconds;
builder.Services.AddSingleton(new UpmsPermissionCache(permissionCacheSeconds, redisMultiplexer, keyPrefix + "perm:"));
builder.Services.AddSingleton(new MessageHistoryStore(redisMultiplexer, keyPrefix + "message:history"));
builder.Services.AddScoped<UpmsApiService>();
builder.Services.AddScoped<UpmsUserService>();
builder.Services.AddScoped<UpmsRoleService>();
builder.Services.AddScoped<UpmsSystemService>();
builder.Services.AddScoped<UpmsOrganizationService>();
builder.Services.AddScoped<UpmsLogService>();
builder.Services.AddScoped<UpmsUserRoleService>();
builder.Services.AddScoped<UpmsUserOrganizationService>();
builder.Services.AddScoped<UpmsRolePermissionService>();
builder.Services.AddScoped<UpmsUserPermissionService>();
builder.Services.AddScoped<UpmsPermissionService>();

// 登录接口限流：默认按 IP 固定窗口；Redis 会话模式下使用 Redis 分布式固定窗口限流
var loginPermitLimit = 10;
if (int.TryParse(builder.Configuration["Zheng:Security:LoginPermitLimit"], out var configuredLoginLimit) && configuredLoginLimit > 0)
    loginPermitLimit = configuredLoginLimit;
var loginWindowSeconds = 60;
if (int.TryParse(builder.Configuration["Zheng:Security:LoginRateLimitWindowSeconds"], out var configuredLoginWindow) && configuredLoginWindow > 0)
    loginWindowSeconds = configuredLoginWindow;
var commentPermitLimit = 10;
if (int.TryParse(builder.Configuration["Zheng:Security:CommentPermitLimit"], out var configuredCommentLimit) && configuredCommentLimit > 0)
    commentPermitLimit = configuredCommentLimit;
var commentWindowSeconds = 60;
if (int.TryParse(builder.Configuration["Zheng:Security:CommentRateLimitWindowSeconds"], out var configuredCommentWindow) && configuredCommentWindow > 0)
    commentWindowSeconds = configuredCommentWindow;
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("login", httpContext =>
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var partitionKey = "login:" + ip;
        if (redisMultiplexer != null)
        {
            return RateLimitPartition.Get(partitionKey, _ =>
                new RedisFixedWindowRateLimiter(
                    redisMultiplexer.GetDatabase(),
                    keyPrefix + "ratelimit:login:" + ip,
                    loginPermitLimit,
                    TimeSpan.FromSeconds(loginWindowSeconds)));
        }
        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = loginPermitLimit,
            Window = TimeSpan.FromSeconds(loginWindowSeconds),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });
    // 评论/回答提交限流：按客户端 IP 固定窗口，默认每分钟 10 次；Redis 会话模式下多实例共享额度
    options.AddPolicy("comment", httpContext =>
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var partitionKey = "comment:" + ip;
        if (redisMultiplexer != null)
        {
            return RateLimitPartition.Get(partitionKey, _ =>
                new RedisFixedWindowRateLimiter(
                    redisMultiplexer.GetDatabase(),
                    keyPrefix + "ratelimit:comment:" + ip,
                    commentPermitLimit,
                    TimeSpan.FromSeconds(commentWindowSeconds)));
        }
        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = commentPermitLimit,
            Window = TimeSpan.FromSeconds(commentWindowSeconds),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = 429;
        context.HttpContext.Response.ContentType = "application/json; charset=utf-8";
        var policy = context.HttpContext.GetEndpoint()?.Metadata
            .GetMetadata<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>()?.PolicyName;
        if (policy == "comment")
        {
            await context.HttpContext.Response.WriteAsJsonAsync(new
            {
                code = 429,
                message = "too many comment submissions",
                data = $"comment rate limit: {commentPermitLimit} per {commentWindowSeconds}s"
            }, cancellationToken);
            return;
        }
        await context.HttpContext.Response.WriteAsJsonAsync(new
        {
            code = 429,
            message = "too many login attempts",
            data = $"login rate limit: {loginPermitLimit} per {loginWindowSeconds}s"
        }, cancellationToken);
    };
});

// CMS 模块服务
builder.Services.AddScoped<CmsArticleService>();
builder.Services.AddScoped<CmsArticleCategoryService>();
builder.Services.AddScoped<CmsArticleTagService>();
builder.Services.AddScoped<CmsCategoryService>();
builder.Services.AddScoped<CmsCategoryTagService>();
builder.Services.AddScoped<CmsCommentService>();
builder.Services.AddScoped<CmsMenuService>();
builder.Services.AddScoped<CmsPageService>();
builder.Services.AddScoped<CmsSettingService>();
builder.Services.AddScoped<CmsSystemService>();
builder.Services.AddScoped<CmsTagService>();
builder.Services.AddScoped<CmsTopicService>();

// UCENTER 模块服务
builder.Services.AddScoped<UcenterOauthService>();
builder.Services.AddScoped<UcenterUserService>();
builder.Services.AddScoped<UcenterUserDetailsService>();
builder.Services.AddScoped<UcenterUserLogService>();
builder.Services.AddScoped<UcenterUserOauthService>();

// PAY 模块服务
builder.Services.AddScoped<PayInOrderService>();
builder.Services.AddScoped<PayInOrderDetailService>();
builder.Services.AddScoped<PayMchService>();
builder.Services.AddScoped<PayOutOrderService>();
builder.Services.AddScoped<PayOutOrderDetailService>();
builder.Services.AddScoped<PayPayService>();
builder.Services.AddScoped<PayTypeService>();
builder.Services.AddScoped<PayVendorService>();
builder.Services.AddScoped<PayVestService>();

// OSS / API / MESSAGE / WECHAT / DEMO 模块服务
builder.Services.AddScoped<AliyunOssService>();
builder.Services.AddSingleton<ApiService>();
builder.Services.AddSingleton<DemoService>();
builder.Services.AddSingleton<WechatAppService>();
builder.Services.Configure<MessageOptions>(builder.Configuration.GetSection("Zheng:Message"));
var messageOptions = builder.Configuration.GetSection("Zheng:Message").Get<MessageOptions>() ?? new MessageOptions();
builder.Services.AddSingleton(new MessageHelper(messageOptions.ServerUrl, messageOptions.AccessKey));

// Cookie 认证 + 在线会话/强制退出校验（对应 Shiro Session + UpmsSessionForceLogoutFilter）
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "zheng-upms-server-session-id";
        options.Cookie.HttpOnly = true;
        options.LoginPath = "/sso/login";
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromMilliseconds(
            builder.Configuration.GetValue<long>("Zheng:Upms:SessionTimeoutMs", 1800000));
        options.Events = new CookieAuthenticationEvents
        {
            OnValidatePrincipal = async context =>
            {
                var store = context.HttpContext.RequestServices.GetRequiredService<IUpmsSessionStore>();
                var sessionId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrEmpty(sessionId) || store.IsForceLogout(sessionId))
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    return;
                }
                var config = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
                var timeout = config.GetValue<long>("Zheng:Upms:SessionTimeoutMs", 1800000);
                store.Touch(sessionId, timeout);
            },
            OnRedirectToLogin = context => WriteAuthErrorAsync(context, 401, "未登录"),
            OnRedirectToAccessDenied = context => WriteAuthErrorAsync(context, 403, "无权限")
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

// 统一异常处理（对应 BaseController.exceptionHandler）
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (Exception ex)
    {
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ZhengException");
        logger.LogError(ex, "统一异常处理：{Path}", context.Request.Path);
        if (!context.Response.HasStarted)
        {
            context.Response.StatusCode = 500;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsJsonAsync(new BaseResult(0, ex.Message, null));
        }
    }
});

app.UseStaticFiles();
app.UseSwagger(options => options.RouteTemplate = "openapi/{documentName}.json");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// 数据库初始化：SQLite 开发库自动建表并导入种子数据；MySQL 使用 sql/zheng.sql 导入
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ZhengDbContext>();
    if (string.Equals(provider, "Sqlite", StringComparison.OrdinalIgnoreCase))
    {
        db.Database.EnsureCreated();
        if (!db.UpmsUsers.Any())
        {
            var seedPath = Path.Combine(AppContext.BaseDirectory, "seed-data.sql");
            if (File.Exists(seedPath))
            {
                var seedSql = await File.ReadAllTextAsync(seedPath);
                await db.Database.ExecuteSqlRawAsync(seedSql);
            }
        }
    }
}

app.MapControllers();
app.MapHub<MessageHub>("/message-hub");
var appStartedAt = DateTimeOffset.UtcNow;
app.MapGet("/health", async (ZhengDbContext db) =>
{
    bool databaseOk;
    try { databaseOk = await db.Database.CanConnectAsync(); }
    catch { databaseOk = false; }
    var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "";
    var provider = builder.Configuration["Database:Provider"];
    if (string.IsNullOrWhiteSpace(provider)) provider = "Sqlite";
    return Results.Ok(new
    {
        status = databaseOk ? "ok" : "degraded",
        framework = ".NET 10",
        database = databaseOk ? "ok" : "unavailable",
        provider,
        version,
        uptimeSeconds = (long)(DateTimeOffset.UtcNow - appStartedAt).TotalSeconds
    });
});
app.MapGet("/swagger", () => Results.Redirect("/openapi.html"));

app.Run();

static async Task WriteAuthErrorAsync(Microsoft.AspNetCore.Authentication.RedirectContext<CookieAuthenticationOptions> context,
    int statusCode, string message)
{
    var request = context.Request;
    var isAjax = string.Equals(request.Headers["X-Requested-With"].FirstOrDefault(), "XMLHttpRequest",
                     StringComparison.OrdinalIgnoreCase)
                 || (request.Headers.Accept.FirstOrDefault()?.Contains("application/json") ?? false);
    if (!isAjax && statusCode == 401 && HttpMethods.IsGet(request.Method))
    {
        var backurl = request.Path + request.QueryString;
        context.Response.Redirect("/sso/login?backurl=" + Uri.EscapeDataString(backurl));
        return;
    }
    context.Response.StatusCode = statusCode;
    context.Response.ContentType = "application/json; charset=utf-8";
    await context.Response.WriteAsJsonAsync(new BaseResult(statusCode, message, null));
}

/// <summary>将控制器上的 ApiOperationAttribute 映射为 OpenAPI summary。</summary>
public class ApiOperationSummaryFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var attribute = context.MethodInfo
            .GetCustomAttributes(typeof(ApiOperationAttribute), false)
            .OfType<ApiOperationAttribute>()
            .FirstOrDefault();
        if (attribute != null) operation.Summary = attribute.Value;
    }
}

public partial class Program
{
}
