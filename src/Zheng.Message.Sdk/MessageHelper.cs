using System.Text;
using System.Text.Json;
using Zheng.Common;

namespace Zheng.Message.Sdk;

/// <summary>
/// 消息推送 HTTP 客户端，对应 zheng-message-sdk 的 MessageHelper。
/// 支持广播 / 主题 / 客户端三种推送类型，并自动附带 accessKey。
/// </summary>
public class MessageHelper
{
    private static readonly HttpClient SharedHttpClient = new();
    private static readonly JsonSerializerOptions SerializeOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };
    private static readonly JsonSerializerOptions DeserializeOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;
    private readonly string _accessKey;

    public MessageHelper() : this("http://127.0.0.1:5005", null, null)
    {
    }

    public MessageHelper(string baseUrl, string accessKey = null, HttpClient httpClient = null)
    {
        _baseUrl = string.IsNullOrWhiteSpace(baseUrl) ? "http://127.0.0.1:5005" : baseUrl.TrimEnd('/');
        _accessKey = accessKey;
        _httpClient = httpClient ?? SharedHttpClient;
    }

    public Task<BaseResult> PublishAsync(PublishDto publishDto)
        => PublishAsync(_baseUrl + "/message/publish", publishDto);

    public Task<BaseResult> BroadcastAsync(object payload, string @namespace = "/")
        => PublishAsync(new PublishDto
        {
            Type = MessageConstants.PUBLISH_TYPE_BROADCAST,
            Namespace = @namespace,
            Payload = payload
        });

    public Task<BaseResult> PublishToTopicsAsync(string[] topics, object payload, string @namespace = "/")
        => PublishAsync(new PublishDto
        {
            Type = MessageConstants.PUBLISH_TYPE_TOPICS,
            Namespace = @namespace,
            Topics = topics,
            Payload = payload
        });

    public Task<BaseResult> PublishToClientsAsync(string[] clients, object payload, string @namespace = "/")
        => PublishAsync(new PublishDto
        {
            Type = MessageConstants.PUBLISH_TYPE_CLIENTS,
            Namespace = @namespace,
            Clients = clients,
            Payload = payload
        });

    public async Task<BaseResult> PublishAsync(string url, PublishDto publishDto)
    {
        if (publishDto == null) return new BaseResult(-1, "error", "publish error");
        if (string.IsNullOrEmpty(publishDto.AccessKey) && !string.IsNullOrEmpty(_accessKey))
            publishDto.AccessKey = _accessKey;
        try
        {
            var json = JsonSerializer.Serialize(publishDto, SerializeOptions);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await _httpClient.PostAsync(url, content);
            if (!response.IsSuccessStatusCode) return new BaseResult(-1, "error", "publish error");
            var text = await response.Content.ReadAsStringAsync();
            var result = JsonSerializer.Deserialize<BaseResult>(text, DeserializeOptions);
            return result ?? new BaseResult(-1, "error", "publish error");
        }
        catch
        {
            return new BaseResult(-1, "error", "publish error");
        }
    }
}
