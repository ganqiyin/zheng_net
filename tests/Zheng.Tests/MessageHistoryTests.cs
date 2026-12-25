using System.Text.Json;
using StackExchange.Redis;
using Xunit;
using Zheng.Message.Sdk;
using Zheng.Platform.Message;

namespace Zheng.Tests;

public class MessageHistoryTests
{
    [Fact]
    public void Redis_Message_History_Is_Shared_And_Newest_First()
    {
        IConnectionMultiplexer connection;
        try
        {
            connection = ConnectionMultiplexer.Connect(new ConfigurationOptions
            {
                EndPoints = { "127.0.0.1:6379" },
                AbortOnConnectFail = true,
                ConnectTimeout = 500,
                SyncTimeout = 500
            });
        }
        catch
        {
            // 本机未运行 Redis 时跳过分布式消息历史用例
            return;
        }

        using (connection)
        {
            var key = "zheng:it:history:" + Guid.NewGuid().ToString("N");
            try
            {
                var writer = new MessageHistoryStore(connection, key);
                var reader = new MessageHistoryStore(connection, key);
                Assert.True(writer.Distributed);

                var first = JsonSerializer.Deserialize<JsonElement>("{\"msg\":\"one\"}");
                var second = JsonSerializer.Deserialize<JsonElement>("{\"msg\":\"two\"}");
                writer.Add(new PublishDto { Type = "broadcast", Namespace = "/" }, first);
                writer.Add(new PublishDto { Type = "topics", Namespace = "/news", Topics = new[] { "news" } }, second);

                var all = reader.Get(10);
                Assert.Equal(2, all.Count);
                Assert.Equal("topics", all[0].Type);
                Assert.Equal("two", ((JsonElement)all[0].Payload).GetProperty("msg").GetString());
                Assert.Equal(new[] { "news" }, all[0].Topics);
                Assert.Equal("broadcast", all[1].Type);

                var filtered = reader.Get(10, "/news");
                Assert.Single(filtered);
                Assert.Equal("two", ((JsonElement)filtered[0].Payload).GetProperty("msg").GetString());
            }
            finally
            {
                connection.GetDatabase().KeyDelete(key);
            }
        }
    }
}
