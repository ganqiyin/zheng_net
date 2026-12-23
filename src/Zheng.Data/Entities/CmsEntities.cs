using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Zheng.Data.Entities;

// 对应 zheng-cms-dao 的 12 张表模型

[Table("cms_article")]
public class CmsArticle
{
    [Key, Column("article_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int ArticleId { get; set; }

    [Column("topic_id")] public int? TopicId { get; set; }
    [Column("title")] public string Title { get; set; }
    [Column("author")] public string Author { get; set; }
    [Column("fromurl")] public string Fromurl { get; set; }
    [Column("image")] public string Image { get; set; }
    [Column("keywords")] public string Keywords { get; set; }
    [Column("description")] public string Description { get; set; }
    [Column("type")] public sbyte? Type { get; set; }
    [Column("allowcomments")] public sbyte? Allowcomments { get; set; }
    [Column("status")] public sbyte? Status { get; set; }
    [Column("content")] public string Content { get; set; }
    [Column("user_id")] public int UserId { get; set; } = 1;
    [Column("readnumber")] public int Readnumber { get; set; }
    [Column("top")] public int Top { get; set; }
    [Column("system_id")] public int? SystemId { get; set; }
    [Column("ctime")] public long Ctime { get; set; }
    [Column("orders")] public long Orders { get; set; }
}

[Table("cms_article_category")]
public class CmsArticleCategory
{
    [Key, Column("article_category_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int ArticleCategoryId { get; set; }

    [Column("article_id")] public int ArticleId { get; set; }
    [Column("category_id")] public int CategoryId { get; set; }
}

[Table("cms_article_tag")]
public class CmsArticleTag
{
    [Key, Column("article_tag_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int ArticleTagId { get; set; }

    [Column("article_id")] public int ArticleId { get; set; }
    [Column("tag_id")] public int TagId { get; set; }
}

[Table("cms_category")]
public class CmsCategory
{
    [Key, Column("category_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int CategoryId { get; set; }

    [Column("pid")] public int? Pid { get; set; }
    [Column("level")] public sbyte Level { get; set; }
    [Column("name")] public string Name { get; set; }
    [Column("description")] public string Description { get; set; }
    [Column("icon")] public string Icon { get; set; }
    [Column("type")] public sbyte? Type { get; set; }
    [Column("alias")] public string Alias { get; set; }
    [Column("system_id")] public int? SystemId { get; set; }
    [Column("ctime")] public long Ctime { get; set; }
    [Column("orders")] public long Orders { get; set; }
}

[Table("cms_category_tag")]
public class CmsCategoryTag
{
    [Key, Column("category_tag_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int CategoryTagId { get; set; }

    [Column("category_id")] public int CategoryId { get; set; }
    [Column("tag_id")] public int TagId { get; set; }
}

[Table("cms_comment")]
public class CmsComment
{
    [Key, Column("comment_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int CommentId { get; set; }

    [Column("pid")] public int? Pid { get; set; }
    [Column("article_id")] public int ArticleId { get; set; }
    [Column("user_id")] public int UserId { get; set; }
    [Column("content")] public string Content { get; set; }
    [Column("status")] public sbyte? Status { get; set; }
    [Column("ip")] public string Ip { get; set; }
    [Column("agent")] public string Agent { get; set; }
    [Column("system_id")] public int? SystemId { get; set; }
    [Column("ctime")] public long Ctime { get; set; }
}

[Table("cms_menu")]
public class CmsMenu
{
    [Key, Column("menu_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int MenuId { get; set; }

    [Column("pid")] public int? Pid { get; set; }
    [Column("name")] public string Name { get; set; }
    [Column("url")] public string Url { get; set; }
    [Column("target")] public string Target { get; set; }
    [Column("orders")] public long? Orders { get; set; }
}

[Table("cms_page")]
public class CmsPage
{
    [Key, Column("page_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int PageId { get; set; }

    [Column("pid")] public int? Pid { get; set; }
    [Column("title")] public string Title { get; set; }
    [Column("alias")] public string Alias { get; set; }
    [Column("content")] public string Content { get; set; }
    [Column("keywords")] public string Keywords { get; set; }
    [Column("description")] public string Description { get; set; }
    [Column("ctime")] public long? Ctime { get; set; }
    [Column("orders")] public long? Orders { get; set; }
}

[Table("cms_setting")]
public class CmsSetting
{
    [Key, Column("setting_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int SettingId { get; set; }

    [Column("setting_key")] public string SettingKey { get; set; }
    [Column("setting_value")] public string SettingValue { get; set; }
}

[Table("cms_system")]
public class CmsSystem
{
    [Key, Column("system_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int SystemId { get; set; }

    [Column("name")] public string Name { get; set; }
    [Column("code")] public string Code { get; set; }
    [Column("description")] public string Description { get; set; }
    [Column("ctime")] public long? Ctime { get; set; }
    [Column("orders")] public long? Orders { get; set; }
}

[Table("cms_tag")]
public class CmsTag
{
    [Key, Column("tag_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int TagId { get; set; }

    [Column("name")] public string Name { get; set; }
    [Column("description")] public string Description { get; set; }
    [Column("icon")] public string Icon { get; set; }
    [Column("type")] public sbyte? Type { get; set; }
    [Column("alias")] public string Alias { get; set; }
    [Column("system_id")] public int? SystemId { get; set; }
    [Column("ctime")] public long Ctime { get; set; }
    [Column("orders")] public long Orders { get; set; }
}

[Table("cms_topic")]
public class CmsTopic
{
    [Key, Column("topic_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int TopicId { get; set; }

    [Column("title")] public string Title { get; set; }
    [Column("description")] public string Description { get; set; }
    [Column("url")] public string Url { get; set; }
    [Column("ctime")] public long? Ctime { get; set; }
}
