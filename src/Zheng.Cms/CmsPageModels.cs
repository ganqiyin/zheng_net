using Zheng.Data.Entities;

namespace Zheng.Cms;

/// <summary>公开站点首页数据：JSON 字段保持 systems/categories/tags，并附带最新文章 latestArticles</summary>
public class HomePageData
{
    public List<CmsSystem> Systems { get; set; }
    public List<CmsCategory> Categories { get; set; }
    public List<CmsTag> Tags { get; set; }
    public List<CmsArticle> LatestArticles { get; set; }
}

/// <summary>频道首页数据：JSON 字段保持 system/categories/tags/articles/total/page/rows，并附带热门文章 hotArticles</summary>
public class ChannelPageData
{
    public CmsSystem System { get; set; }
    public List<CmsCategory> Categories { get; set; }
    public List<CmsTag> Tags { get; set; }
    public List<CmsArticle> Articles { get; set; }
    public List<CmsArticle> HotArticles { get; set; }
    public long Total { get; set; }
    public int Page { get; set; }
    public int Rows { get; set; }
}

/// <summary>类目页数据：JSON 字段保持 system/category/articles/total/page/rows，并附带热门文章 hotArticles</summary>
public class CategoryPageData
{
    public CmsSystem System { get; set; }
    public CmsCategory Category { get; set; }
    public List<CmsArticle> Articles { get; set; }
    public List<CmsArticle> HotArticles { get; set; }
    public long Total { get; set; }
    public int Page { get; set; }
    public int Rows { get; set; }
}

/// <summary>标签页数据：JSON 字段保持 system/tag/articles/total/page/rows，并附带热门文章 hotArticles</summary>
public class TagPageData
{
    public CmsSystem System { get; set; }
    public CmsTag Tag { get; set; }
    public List<CmsArticle> Articles { get; set; }
    public List<CmsArticle> HotArticles { get; set; }
    public long Total { get; set; }
    public int Page { get; set; }
    public int Rows { get; set; }
}

/// <summary>文章/问答详情页数据：JSON 字段保持 article/system/comments，并附带热门文章 hotArticles、相关文章 relatedArticles 与上一篇/下一篇</summary>
public class ArticlePageData
{
    public CmsArticle Article { get; set; }
    public CmsSystem System { get; set; }
    public List<CmsComment> Comments { get; set; }
    public List<CmsArticle> HotArticles { get; set; }
    public List<CmsArticle> RelatedArticles { get; set; }
    public CmsArticle PrevArticle { get; set; }
    public CmsArticle NextArticle { get; set; }
    public int CommentTotal { get; set; }
}

/// <summary>搜索结果页数据：JSON 字段保持 keyword/articles/total/page/rows</summary>
public class SearchPageData
{
    public string Keyword { get; set; }
    public List<CmsArticle> Articles { get; set; }
    public long Total { get; set; }
    public int Page { get; set; }
    public int Rows { get; set; }
}

/// <summary>专题列表页数据：JSON 字段保持 topics/total/page/rows</summary>
public class TopicListPageData
{
    public List<CmsTopic> Topics { get; set; }
    public long Total { get; set; }
    public int Page { get; set; }
    public int Rows { get; set; }
}
