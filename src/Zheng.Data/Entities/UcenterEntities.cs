using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Zheng.Data.Entities;

// 对应 zheng-ucenter-dao 的 5 张表模型

[Table("ucenter_oauth")]
public class UcenterOauth
{
    [Key, Column("oauth_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int OauthId { get; set; }

    [Column("name")] public string Name { get; set; }
}

[Table("ucenter_user")]
public class UcenterUser
{
    [Key, Column("user_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int UserId { get; set; }

    [Column("password")] public string Password { get; set; }
    [Column("salt")] public string Salt { get; set; }
    [Column("nickname")] public string Nickname { get; set; }
    [Column("sex")] public sbyte? Sex { get; set; } = 0;
    [Column("avatar")] public string Avatar { get; set; }
    [Column("create_time")] public DateTime CreateTime { get; set; } = DateTime.Now;
    [Column("create_ip")] public string CreateIp { get; set; }
    [Column("last_login_time")] public DateTime? LastLoginTime { get; set; }
    [Column("last_login_ip")] public string LastLoginIp { get; set; }
}

[Table("ucenter_user_details")]
public class UcenterUserDetails
{
    [Key, Column("user_id"), DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int UserId { get; set; }

    [Column("signature")] public string Signature { get; set; }
    [Column("real_name")] public string RealName { get; set; }
    [Column("birthday")] public DateTime? Birthday { get; set; }
    [Column("question")] public string Question { get; set; }
    [Column("answer")] public string Answer { get; set; }
}

[Table("ucenter_user_log")]
public class UcenterUserLog
{
    [Key, Column("user_log_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int UserLogId { get; set; }

    [Column("user_id")] public int? UserId { get; set; }
    [Column("content")] public byte[] Content { get; set; }
    [Column("ip")] public string Ip { get; set; }
    [Column("agent")] public byte[] Agent { get; set; }
    [Column("create_time")] public DateTime CreateTime { get; set; } = DateTime.Now;
}

[Table("ucenter_user_oauth")]
public class UcenterUserOauth
{
    [Key, Column("user_oauth_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int UserOauthId { get; set; }

    [Column("user_id")] public int UserId { get; set; }
    [Column("oauth_id")] public int OauthId { get; set; }
    [Column("open_id")] public byte[] OpenId { get; set; }
    [Column("status")] public sbyte? Status { get; set; }
    [Column("create_time")] public DateTime CreateTime { get; set; } = DateTime.Now;
}
