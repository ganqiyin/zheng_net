using System.Threading.RateLimiting;
using StackExchange.Redis;
using Xunit;

namespace Zheng.Tests;

public class RateLimitTests
{
    [Fact]
    public void Redis_Fixed_Window_Limiter_Enforces_Limit_Across_Instances()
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
            // 本机未运行 Redis 时跳过分布式限流用例
            return;
        }

        using (connection)
        {
            var key = "zheng:it:ratelimit:" + Guid.NewGuid().ToString("N") + ":login";
            var limiterA = new RedisFixedWindowRateLimiter(connection.GetDatabase(), key, 2, TimeSpan.FromSeconds(30));
            var limiterB = new RedisFixedWindowRateLimiter(connection.GetDatabase(), key, 2, TimeSpan.FromSeconds(30));
            try
            {
                using (var first = limiterA.AttemptAcquire(1))
                    Assert.True(first.IsAcquired);
                using (var second = limiterB.AttemptAcquire(1))
                    Assert.True(second.IsAcquired);

                using var third = limiterA.AttemptAcquire(1);
                Assert.False(third.IsAcquired);
                Assert.NotEmpty(third.MetadataNames);
                Assert.True(third.TryGetMetadata(third.MetadataNames.First(), out var retryAfter));
                Assert.IsType<TimeSpan>(retryAfter);
                Assert.True((TimeSpan)retryAfter > TimeSpan.Zero);
            }
            finally
            {
                connection.GetDatabase().KeyDelete(key);
                limiterA.Dispose();
                limiterB.Dispose();
            }
        }
    }
}
