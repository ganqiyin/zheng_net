using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;

namespace Zheng.Message.Sdk;

/// <summary>
/// SignalR 客户端 SDK，替代原 zheng-message-sdk 的 Socket.IO 客户端调用方。
/// 连接 /message-hub，支持注册 clientId、订阅 topics、接收 message(payload, namespace) 推送。
/// </summary>
public class MessageClient : IAsyncDisposable
{
    private readonly HubConnection _connection;

    /// <summary>收到服务端 message 事件（payload, namespace）。</summary>
    public event Action<JsonElement, string> MessageReceived;

    public event Func<Exception, Task> Closed;

    public event Func<Exception, Task> Reconnecting;

    public bool IsConnected => _connection.State == HubConnectionState.Connected;

    public MessageClient(string hubUrl, string accessKey = null)
    {
        if (string.IsNullOrWhiteSpace(hubUrl))
            throw new ArgumentException("hubUrl 不能为空", nameof(hubUrl));

        var url = hubUrl;
        if (!string.IsNullOrEmpty(accessKey))
        {
            url += (url.Contains('?') ? "&" : "?") + "accessKey=" + Uri.EscapeDataString(accessKey);
        }

        _connection = new HubConnectionBuilder()
            .WithUrl(url)
            .WithAutomaticReconnect()
            .Build();

        _connection.On<JsonElement, string>("message", (payload, @namespace) =>
        {
            MessageReceived?.Invoke(payload, @namespace);
        });

        _connection.Closed += error =>
        {
            if (Closed != null) return Closed(error);
            return Task.CompletedTask;
        };

        _connection.Reconnecting += error =>
        {
            if (Reconnecting != null) return Reconnecting(error);
            return Task.CompletedTask;
        };
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
        => await _connection.StartAsync(cancellationToken);

    public async Task StopAsync(CancellationToken cancellationToken = default)
        => await _connection.StopAsync(cancellationToken);

    /// <summary>注册客户端标识，用于点对点推送（type=clients）。</summary>
    public Task RegisterAsync(string clientId, CancellationToken cancellationToken = default)
        => _connection.InvokeAsync("Register", clientId, cancellationToken);

    /// <summary>订阅主题列表，用于主题推送（type=topics）。</summary>
    public Task SubscribeTopicsAsync(string[] topics, CancellationToken cancellationToken = default)
        => _connection.InvokeAsync("SubscribeTopics", topics, cancellationToken);

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
    }
}
