using Zheng.Upms;

namespace Zheng.Tests;

public class SessionStoreTests
{
    [Fact]
    public void SessionLifecycle_And_CodeFlow()
    {
        var store = new UpmsSessionStore();
        const long timeout = 60000;
        store.Create("sid-1", "admin", "UA", "127.0.0.1", timeout);

        var session = store.Get("sid-1");
        Assert.NotNull(session);
        Assert.Equal("admin", session.Username);
        Assert.Equal("on_line", session.Status);
        Assert.True(store.Touch("sid-1", timeout));
        Assert.False(store.IsForceLogout("sid-1"));

        var code = store.IssueCode("sid-1", 60);
        Assert.False(string.IsNullOrEmpty(code));
        Assert.True(store.ValidateCode(code));
        Assert.Equal(code, store.GetCodeBySession("sid-1"));

        var (total, rows) = store.GetActiveSessions(0, 10);
        Assert.Equal(1, total);
        Assert.Single(rows);

        store.MarkForceLogout("sid-1");
        Assert.True(store.IsForceLogout("sid-1"));
        Assert.Equal("force_logout", store.Get("sid-1").Status);
    }

    [Fact]
    public void SessionRemove_ClearsSessionAndCode()
    {
        var store = new UpmsSessionStore();
        store.Create("sid-2", "user", "UA", "127.0.0.1", 60000);
        var code = store.IssueCode("sid-2", 60);
        store.Remove("sid-2");
        Assert.Null(store.Get("sid-2"));
        Assert.False(store.ValidateCode(code));
        Assert.Null(store.GetCodeBySession("sid-2"));
        Assert.Equal(0, store.GetActiveSessions(0, 10).total);
    }

    [Fact]
    public void Forceout_MultipleIds_MarksAll()
    {
        var store = new UpmsSessionStore();
        store.Create("a", "u1", "UA", "127.0.0.1", 60000);
        store.Create("b", "u2", "UA", "127.0.0.1", 60000);
        Assert.Equal(2, store.Forceout("a,b"));
        Assert.True(store.IsForceLogout("a"));
        Assert.True(store.IsForceLogout("b"));
    }
}
