using Zheng.Common;

namespace Zheng.Tests;

public class CommonTests
{
    [Fact]
    public void Md5Util_MatchesOriginalAdminPasswordHash()
    {
        // 原项目种子数据 admin 的密码哈希：MD5("123456" + salt) 大写
        const string salt = "66f1b370c660445a8657bf8bf1794486";
        Assert.Equal("3038D9CB63B3152A79B8153FB06C02F7", MD5Util.md5("123456" + salt));
    }

    [Theory]
    [InlineData("user_name", "UserName")]
    [InlineData("cms_article", "CmsArticle")]
    [InlineData("name", "Name")]
    public void StringUtil_LineToHump(string line, string hump)
    {
        Assert.Equal(hump, StringUtil.LineToHump(line));
    }

    [Fact]
    public void StringUtil_HumpToLine_And_LowerFirst()
    {
        Assert.Equal("user_name", StringUtil.HumpToLine("userName"));
        Assert.Equal("userId", StringUtil.ToLowerCaseFirstOne("UserId"));
        Assert.Equal(string.Empty, StringUtil.ToLowerCaseFirstOne(""));
    }

    [Fact]
    public void Validator_Length_And_NotNull()
    {
        var validator = new Validator().Length("", 1, 20, "名称").NotNull(null, "姓名");
        Assert.False(validator.IsSuccess);
        Assert.Equal(2, validator.Errors.Count);
        Assert.Contains("名称", validator.Errors[0].Message);
        Assert.Contains("姓名", validator.Errors[1].Message);
    }

    [Fact]
    public void Validator_Success()
    {
        var validator = new Validator().Length("合法名称", 1, 20, "名称").NotNull("张三", "姓名");
        Assert.True(validator.IsSuccess);
        Assert.Empty(validator.Errors);
    }

    [Fact]
    public void Snowflake_GeneratesUniqueIncreasingIds()
    {
        var worker = new SnowflakeIdWorker(1, 1);
        var ids = Enumerable.Range(0, 1000).Select(_ => worker.NextId()).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.True(ids.SequenceEqual(ids.OrderBy(x => x)));
    }

    [Fact]
    public void Paginator_CalculatesTotalPage_AndHtml()
    {
        var paginator = new Paginator(55, 2, 10, "/manage/user/index", "page=2&search=a");
        Assert.Equal(6, paginator.TotalPage);
        Assert.Equal(2, paginator.Page);
        var html = paginator.GetHtml();
        Assert.Contains("上一页", html);
        Assert.Contains("下一页", html);
        Assert.Contains("page=3", html);
        Assert.Contains("search=a", html);
    }

    [Fact]
    public void BaseResult_Properties()
    {
        var result = new BaseResult(1, "success", "data");
        Assert.Equal(1, result.Code);
        Assert.Equal("success", result.Message);
        Assert.Equal("data", result.Data);
    }
}
