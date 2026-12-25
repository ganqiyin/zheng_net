using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using Zheng.Common;
using Zheng.Message.Sdk;

namespace Zheng.Platform.Api
{
    public static class ApiResultConstant
    {
        public static readonly (int Code, string Message) SUCCESS = (1, "success");
    }

    public class ApiResult : BaseResult
    {
        public ApiResult((int Code, string Message) constant, object data) : base(constant.Code, constant.Message, data) { }
        public ApiResult(int code, string message, object data) : base(code, message, data) { }
    }

    /// <summary>对应 com.zheng.api.rpc.api.ApiService / ApiServiceImpl</summary>
    public class ApiService
    {
        public virtual string Hello(string name) => "hello," + name + "!";
    }

    /// <summary>对应 com.zheng.api.server.controller.TestController</summary>
    public class ApiTestController : ControllerBase
    {
        private readonly ApiService _apiService;
        public ApiTestController(ApiService apiService) => _apiService = apiService;

        [HttpGet("/test")]
        public string Test() => _apiService.Hello("world");
    }
}

namespace Zheng.Platform.Message
{
    /// <summary>
    /// SignalR Hub，替代原 netty-socketio 服务端（ZhengMessageServer，原 SocketIO 端口 8882）。
    /// 客户端在连接 URL 上携带 accessKey（?accessKey=1）鉴权，可调用
    /// Register(clientId)/SubscribeTopics(topics) 建立点对点与主题订阅关系。
    /// </summary>
    public class MessageHub : Hub
    {
        private static readonly ConcurrentDictionary<string, string> ClientMap = new();
        private readonly MessageOptions _options;

        public MessageHub(IOptions<MessageOptions> options)
        {
            _options = options?.Value ?? new MessageOptions();
        }

        public override async Task OnConnectedAsync()
        {
            var http = Context.GetHttpContext();
            var accessKey = http?.Request.Query["accessKey"].FirstOrDefault()
                            ?? http?.Request.Headers["X-AccessKey"].FirstOrDefault();
            if (!MessageAuth.IsValid(_options, accessKey))
            {
                Context.Abort();
                return;
            }
            await base.OnConnectedAsync();
        }

        public async Task Register(string clientId)
        {
            if (string.IsNullOrWhiteSpace(clientId)) return;
            ClientMap[clientId] = Context.ConnectionId;
            await Groups.AddToGroupAsync(Context.ConnectionId, "client:" + clientId);
        }

        public async Task SubscribeTopics(string[] topics)
        {
            if (topics == null) return;
            foreach (var topic in topics.Where(t => !string.IsNullOrWhiteSpace(t)))
                await Groups.AddToGroupAsync(Context.ConnectionId, "topic:" + topic);
        }

        public override Task OnDisconnectedAsync(Exception exception)
        {
            foreach (var kv in ClientMap.Where(kv => kv.Value == Context.ConnectionId).ToList())
                ClientMap.TryRemove(kv.Key, out _);
            return base.OnDisconnectedAsync(exception);
        }

        public static string ResolveConnectionId(string clientId)
            => ClientMap.TryGetValue(clientId, out var id) ? id : null;
    }

    /// <summary>消息历史条目</summary>
    public class MessageHistoryItem
    {
        public string Type { get; set; }
        public string Namespace { get; set; }
        public object Payload { get; set; }
        public string[] Topics { get; set; }
        public string[] Clients { get; set; }
        public DateTimeOffset Time { get; set; }
    }

    /// <summary>
    /// 消息历史存储：默认进程内环形缓冲（保留最近 200 条，重启后清空）；
    /// 提供 Redis 连接时写入 Redis 列表（LPUSH + LTRIM 0..199），实现跨实例/重启持久化，
    /// Redis 异常时自动降级为进程内缓冲。
    /// </summary>
    public class MessageHistoryStore
    {
        private const int MaxItems = 200;
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private readonly object _lock = new();
        private readonly Queue<MessageHistoryItem> _items = new();
        private readonly StackExchange.Redis.IDatabase _redis;
        private readonly string _redisKey;

        public MessageHistoryStore() : this(null, "zheng:upms:message:history")
        {
        }

        public MessageHistoryStore(StackExchange.Redis.IConnectionMultiplexer redis, string redisKey)
        {
            _redis = redis?.GetDatabase();
            _redisKey = string.IsNullOrWhiteSpace(redisKey) ? "zheng:upms:message:history" : redisKey;
        }

        public bool Distributed => _redis != null;

        public void Add(PublishDto dto, object payload)
        {
            if (dto == null) return;
            var item = new MessageHistoryItem
            {
                Type = dto.Type,
                Namespace = dto.Namespace,
                Payload = payload,
                Topics = dto.Topics ?? Array.Empty<string>(),
                Clients = dto.Clients ?? Array.Empty<string>(),
                Time = DateTimeOffset.UtcNow
            };
            if (_redis != null)
            {
                try
                {
                    _redis.ListLeftPush(_redisKey, JsonSerializer.Serialize(item, JsonOptions));
                    _redis.ListTrim(_redisKey, 0, MaxItems - 1);
                    return;
                }
                catch
                {
                    // Redis 不可用时降级为进程内缓冲
                }
            }
            lock (_lock)
            {
                _items.Enqueue(item);
                while (_items.Count > MaxItems) _items.Dequeue();
            }
        }

        public List<MessageHistoryItem> Get(int limit, string ns = null)
        {
            if (limit <= 0) limit = 20;
            if (limit > MaxItems) limit = MaxItems;
            if (_redis != null)
            {
                try
                {
                    var values = _redis.ListRange(_redisKey, 0, MaxItems - 1);
                    var list = new List<MessageHistoryItem>();
                    foreach (var value in values)
                    {
                        if (value.IsNullOrEmpty) continue;
                        var item = JsonSerializer.Deserialize<MessageHistoryItem>(value.ToString(), JsonOptions);
                        if (item == null) continue;
                        if (!string.IsNullOrWhiteSpace(ns) &&
                            !string.Equals(item.Namespace ?? "/", ns, StringComparison.Ordinal)) continue;
                        list.Add(item);
                        if (list.Count >= limit) break;
                    }
                    return list;
                }
                catch
                {
                    // Redis 不可用时降级为进程内缓冲
                }
            }
            lock (_lock)
            {
                IEnumerable<MessageHistoryItem> query = _items;
                if (!string.IsNullOrWhiteSpace(ns))
                    query = query.Where(x => string.Equals(x.Namespace ?? "/", ns, StringComparison.Ordinal));
                return query.Reverse().Take(limit).ToList();
            }
        }
    }

    public static class MessageBroadcaster
    {
        public static async Task<BaseResult> PublishAsync(IHubContext<MessageHub> hubContext, PublishDto dto, MessageHistoryStore history = null)
        {
            if (hubContext == null) return new BaseResult(-1, "error", "publish error");
            if (dto == null || string.IsNullOrWhiteSpace(dto.Type))
                return new BaseResult(-1, "error", "publish error");

            var payload = dto.Payload is JsonElement je
                ? JsonSerializer.Deserialize<object>(je.GetRawText())
                : dto.Payload;

            switch (dto.Type)
            {
                case MessageConstants.PUBLISH_TYPE_BROADCAST:
                    await hubContext.Clients.All.SendAsync("message", payload, dto.Namespace);
                    break;
                case MessageConstants.PUBLISH_TYPE_TOPICS:
                    foreach (var topic in dto.Topics ?? Array.Empty<string>())
                        await hubContext.Clients.Group("topic:" + topic).SendAsync("message", payload, dto.Namespace);
                    break;
                case MessageConstants.PUBLISH_TYPE_CLIENTS:
                    foreach (var client in dto.Clients ?? Array.Empty<string>())
                    {
                        var connectionId = MessageHub.ResolveConnectionId(client);
                        if (!string.IsNullOrEmpty(connectionId))
                            await hubContext.Clients.Client(connectionId).SendAsync("message", payload, dto.Namespace);
                        else
                            await hubContext.Clients.Group("client:" + client).SendAsync("message", payload, dto.Namespace);
                    }
                    break;
                default:
                    return new BaseResult(-1, "error", "publish error");
            }
            history?.Add(dto, payload);
            return new BaseResult(1, "success", null);
        }
    }

    /// <summary>对应 com.zheng.message.server.controller.IndexController</summary>
    public class MessageIndexController : ControllerBase
    {
        [HttpGet("/index")]
        public string Index() => "index";
    }

    /// <summary>对应消息推送 HTTP 接口（原 MessageHelper 调用 http://localhost:8881/message/publish）</summary>
    public class MessagePublishController : ControllerBase
    {
        private readonly IHubContext<MessageHub> _hubContext;
        private readonly MessageOptions _options;
        private readonly MessageHistoryStore _history;

        public MessagePublishController(IHubContext<MessageHub> hubContext, IOptions<MessageOptions> options, MessageHistoryStore history)
        {
            _hubContext = hubContext;
            _options = options?.Value ?? new MessageOptions();
            _history = history;
        }

        [HttpPost("/message/publish")]
        public async Task<BaseResult> Publish([FromBody] PublishDto publishDto)
        {
            var accessKey = publishDto?.AccessKey;
            if (string.IsNullOrEmpty(accessKey))
                accessKey = Request.Headers["X-AccessKey"].FirstOrDefault();
            if (!MessageAuth.IsValid(_options, accessKey))
                return new BaseResult(401, "unauthorized", "invalid accessKey");
            return await MessageBroadcaster.PublishAsync(_hubContext, publishDto, _history);
        }
    }

    /// <summary>消息历史查询接口（返回最近推送记录，最新在前）</summary>
    public class MessageHistoryController : ControllerBase
    {
        private readonly MessageHistoryStore _history;
        private readonly MessageOptions _options;

        public MessageHistoryController(MessageHistoryStore history, IOptions<MessageOptions> options)
        {
            _history = history;
            _options = options?.Value ?? new MessageOptions();
        }

        [HttpGet("/message/history")]
        public BaseResult History(
            [FromQuery] int limit = 20,
            [FromQuery(Name = "namespace")] string ns = null,
            [FromQuery] string accessKey = null)
        {
            var key = string.IsNullOrEmpty(accessKey)
                ? Request.Headers["X-AccessKey"].FirstOrDefault()
                : accessKey;
            if (!MessageAuth.IsValid(_options, key))
                return new BaseResult(401, "unauthorized", "invalid accessKey");
            return new BaseResult(1, "success", _history.Get(limit, ns));
        }
    }
}

namespace Zheng.Platform.Wechat
{
    /// <summary>对应 zheng-wechat-mp 的 App 服务桩（原项目仅有骨架）</summary>
    public class WechatAppService
    {
        public virtual string Ping() => "zheng-wechat";
    }
}

namespace Zheng.Platform.Demo
{
    /// <summary>对应 com.zheng.demo.rpc.api.DemoService / DemoServiceImpl</summary>
    public class DemoService
    {
        public virtual string SayHello(string name) => "hello," + name + "!";
    }

    public class DemoUser
    {
        public long Id { get; set; }
        public int Age { get; set; }
        public string Name { get; set; }
    }

    /// <summary>对应 com.zheng.demo.web.controller.IndexController</summary>
    public class DemoIndexController : ControllerBase
    {
        private readonly DemoService _demoService;
        public DemoIndexController(DemoService demoService) => _demoService = demoService;

        [HttpGet("/jsp")]
        public IActionResult Jsp() => Content("<!doctype html><meta charset=\"utf-8\"><h1>zheng demo</h1><p>jsp/index</p>", "text/html; charset=utf-8");

        [HttpGet("/thymeleaf")]
        public object Thymeleaf()
        {
            var users = new List<DemoUser>
            {
                new() { Id = 1L, Age = 11, Name = "zhangsan" },
                new() { Id = 2L, Age = 22, Name = "lisi" }
            };
            return new { host = _demoService.SayHello("http://www.zhangshuzheng.cn/"), users };
        }
    }
}
