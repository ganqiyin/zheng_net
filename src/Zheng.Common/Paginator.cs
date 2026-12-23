using System.Text;

namespace Zheng.Common;

/// <summary>
/// 分页实体类（对应 com.zheng.common.util.Paginator）
/// </summary>
public class Paginator
{
    public long Total { get; set; }
    public int Page { get; set; } = 1;
    public long TotalPage { get; set; } = 1;
    public int Rows { get; set; } = 10;
    public int Step { get; set; } = 5;
    public string Param { get; set; } = "page";
    public string Url { get; set; } = "";
    public string Query { get; set; } = "";

    public Paginator()
    {
    }

    public Paginator(long total, int page, int rows, string url = "", string query = "")
    {
        Total = total;
        Page = page;
        Rows = rows;
        Url = url ?? "";
        Query = query ?? "";
        InitTotalPage();
    }

    public void InitTotalPage()
    {
        TotalPage = Total % Rows == 0 ? Total / Rows : Total / Rows + 1;
        if (Page > TotalPage) Page = (int)TotalPage;
        if (Page < 1) Page = 1;
    }

    public string GetHtml()
    {
        var url = Url;
        if (Query != null)
        {
            var parts = Query.Split('&').Where(q => !q.StartsWith(Param)).ToList();
            if (parts.Count > 0) url += "?" + string.Join("&", parts);
        }

        var pages = new StringBuilder();
        var pageCount = (int)Math.Ceiling((double)Total / Rows);
        if (pageCount <= 1) return "";
        if (Page > pageCount) Page = pageCount;
        if (Page <= 0) Page = 1;

        string Link(string text, int target, string cls = null)
        {
            var sep = url.Contains("?") ? "&" : "?";
            var clsAttr = cls == null ? "" : $" class=\"{cls}\"";
            return $"<a{clsAttr} href=\"{url}{sep}{Param}={target}\">{text}</a>\n";
        }

        if (Page > 1) pages.Append(Link("上一页", Page - 1, "prev"));
        else pages.Append("<a class=\"prev\" href=\"javascript:;\" style=\"color:#ccc\">上一页</a>\n");

        if (pageCount > Step)
        {
            var listBegin = Page - (int)Math.Floor((double)Step / 2);
            if (listBegin < 1) listBegin = 1;
            if (listBegin >= 2) pages.Append(Link("1", 1) + " ... \n");
            if (pageCount - Page >= Page - listBegin)
            {
                for (var i = listBegin; i < listBegin + Step; i++)
                    pages.Append(i != Page ? Link(i.ToString(), i) : $"<span class=\"current\">{i}</span>\n");
                if (listBegin + Step <= pageCount) pages.Append(" ... " + Link(pageCount.ToString(), pageCount));
            }
            else
            {
                for (var i = pageCount - Step + 1; i <= pageCount; i++)
                    pages.Append(i != Page ? Link(i.ToString(), i) : $"<span class=\"current\">{i}</span>\n");
            }
        }
        else
        {
            for (var i = 1; i <= pageCount; i++)
                pages.Append(i != Page ? Link(i.ToString(), i) : $"<span class=\"current\">{i}</span>\n");
        }

        if (Page < pageCount) pages.Append(Link("下一页", Page + 1, "next"));
        else pages.Append("<a class=\"next\" href=\"javascript:;\" style=\"color:#ccc\">下一页</a>\n");
        return pages.ToString();
    }
}
