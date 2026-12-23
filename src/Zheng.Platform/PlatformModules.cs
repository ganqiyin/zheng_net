using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Zheng.Common;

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
    public static class MessageConstants
    {
        public const string PUBLISH_TYPE_BROADCAST = "broadcast";
        public const string PUBLISH_TYPE_TOPICS = "topics";
        public const string PUBLISH_TYPE_CLIENTS = "clients";
    }

    public class PublishDto
    {
        public string Type { get; set; }
        public string Namespace { get; set; }
        public string AccessKey { get; set; }
        public string[] Topics { get; set; }
        public string[] Clients { get; set; }
        public object Payload { get; set; }
    }

    /// <summary>
    /// SignalR Hub，替代原 netty-socketio 服务端（ZhengMessageServer，原 SocketIO 端口 8882）。
    /// 客户端可调用 Register(clientId)/SubscribeTopics(topics) 建立点对点与主题订阅关系。
    /// </summary>
    public class MessageHub : Hub
    {
        private static readonly ConcurrentDictionary<string, string> ClientMap = new();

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

    public static class MessageBroadcaster
    {
        public static async Task<BaseResult> PublishAsync(IHubContext<MessageHub> hubContext, PublishDto dto)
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
        public MessagePublishController(IHubContext<MessageHub> hubContext) => _hubContext = hubContext;

        [HttpPost("/message/publish")]
        public async Task<BaseResult> Publish([FromBody] PublishDto publishDto)
            => await MessageBroadcaster.PublishAsync(_hubContext, publishDto);
    }

    /// <summary>对应 zheng-message-sdk 的 MessageHelper（HTTP 推送客户端）</summary>
    public class MessageHelper
    {
        private static readonly HttpClient HttpClient = new();

        public async Task<BaseResult> PublishAsync(string url, PublishDto publishDto)
        {
            try
            {
                var json = JsonSerializer.Serialize(publishDto, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                });
                using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
                using var response = await HttpClient.PostAsync(url, content);
                if (!response.IsSuccessStatusCode) return new BaseResult(-1, "error", "publish error");
                var text = await response.Content.ReadAsStringAsync();
                var result = JsonSerializer.Deserialize<BaseResult>(text, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                return result ?? new BaseResult(-1, "error", "publish error");
            }
            catch
            {
                return new BaseResult(-1, "error", "publish error");
            }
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
