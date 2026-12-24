using Zheng.Message.Sdk;
using Zheng.Platform.Message;
using Xunit;

namespace Zheng.Tests;

public class MessageTests
{
    [Fact]
    public void MessageAuth_Validates_AccessKey()
    {
        var options = new MessageOptions { AccessKey = "secret" };
        Assert.False(MessageAuth.IsValid(options, null));
        Assert.False(MessageAuth.IsValid(options, "wrong"));
        Assert.True(MessageAuth.IsValid(options, "secret"));
        Assert.True(MessageAuth.IsValid(new MessageOptions { AccessKey = "" }, null));
    }

    [Fact]
    public async Task MessageBroadcaster_InvalidDto_ReturnsError()
    {
        var result = await MessageBroadcaster.PublishAsync(null, new PublishDto());
        Assert.Equal(-1, result.Code);
        Assert.Equal("error", result.Message);
    }
}
