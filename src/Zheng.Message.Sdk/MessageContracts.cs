namespace Zheng.Message.Sdk;

public static class MessageConstants
{
    public const string PUBLISH_TYPE_BROADCAST = "broadcast";
    public const string PUBLISH_TYPE_TOPICS = "topics";
    public const string PUBLISH_TYPE_CLIENTS = "clients";
}

/// <summary>
/// 推送消息体（对应 com.zheng.message.sdk.PublishDto）。
/// </summary>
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
/// 消息服务配置（Zheng:Message 配置节）。
/// AccessKey 为空表示不启用鉴权；配置后 HTTP 推送与 SignalR 连接均需携带。
/// </summary>
public class MessageOptions
{
    public string AccessKey { get; set; } = "1";
    public string ServerUrl { get; set; } = "http://127.0.0.1:5005";
}

public static class MessageAuth
{
    public static bool IsValid(MessageOptions options, string accessKey)
    {
        if (options == null || string.IsNullOrEmpty(options.AccessKey)) return true;
        return string.Equals(options.AccessKey, accessKey, StringComparison.Ordinal);
    }
}
