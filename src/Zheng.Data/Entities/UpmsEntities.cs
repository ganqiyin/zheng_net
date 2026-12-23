using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Zheng.Data.Entities;

// 对应 zheng-upms-dao 的 10 张表模型

[Table("upms_user")]
public class UpmsUser
{
    [Key, Column("user_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int UserId { get; set; }

    [Column("username")] public string Username { get; set; }
    [Column("password")] public string Password { get; set; }
    [Column("salt")] public string Salt { get; set; }
    [Column("realname")] public string Realname { get; set; }
    [Column("avatar")] public string Avatar { get; set; }
    [Column("phone")] public string Phone { get; set; }
    [Column("email")] public string Email { get; set; }
    [Column("sex")] public sbyte? Sex { get; set; }
    [Column("locked")] public sbyte? Locked { get; set; }
    [Column("ctime")] public long? Ctime { get; set; }
}

[Table("upms_role")]
public class UpmsRole
{
    [Key, Column("role_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int RoleId { get; set; }

    [Column("name")] public string Name { get; set; }
    [Column("title")] public string Title { get; set; }
    [Column("description")] public string Description { get; set; }
    [Column("ctime")] public long Ctime { get; set; }
    [Column("orders")] public long Orders { get; set; }
}

[Table("upms_permission")]
public class UpmsPermission
{
    [Key, Column("permission_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int PermissionId { get; set; }

    [Column("system_id")] public int SystemId { get; set; }
    [Column("pid")] public int? Pid { get; set; }
    [Column("name")] public string Name { get; set; }
    [Column("type")] public sbyte? Type { get; set; }
    [Column("permission_value")] public string PermissionValue { get; set; }
    [Column("uri")] public string Uri { get; set; }
    [Column("icon")] public string Icon { get; set; }
    [Column("status")] public sbyte? Status { get; set; }
    [Column("ctime")] public long? Ctime { get; set; }
    [Column("orders")] public long? Orders { get; set; }
}

[Table("upms_system")]
public class UpmsSystem
{
    [Key, Column("system_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int SystemId { get; set; }

    [Column("icon")] public string Icon { get; set; }
    [Column("banner")] public string Banner { get; set; }
    [Column("theme")] public string Theme { get; set; }
    [Column("basepath")] public string Basepath { get; set; }
    [Column("status")] public sbyte? Status { get; set; }
    [Column("name")] public string Name { get; set; }
    [Column("title")] public string Title { get; set; }
    [Column("description")] public string Description { get; set; }
    [Column("ctime")] public long? Ctime { get; set; }
    [Column("orders")] public long? Orders { get; set; }
}

[Table("upms_organization")]
public class UpmsOrganization
{
    [Key, Column("organization_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int OrganizationId { get; set; }

    [Column("pid")] public int? Pid { get; set; }
    [Column("name")] public string Name { get; set; }
    [Column("description")] public string Description { get; set; }
    [Column("ctime")] public long? Ctime { get; set; }
}

[Table("upms_role_permission")]
public class UpmsRolePermission
{
    [Key, Column("role_permission_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int RolePermissionId { get; set; }

    [Column("role_id")] public int RoleId { get; set; }
    [Column("permission_id")] public int PermissionId { get; set; }
}

[Table("upms_user_organization")]
public class UpmsUserOrganization
{
    [Key, Column("user_organization_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int UserOrganizationId { get; set; }

    [Column("user_id")] public int UserId { get; set; }
    [Column("organization_id")] public int OrganizationId { get; set; }
}

[Table("upms_user_permission")]
public class UpmsUserPermission
{
    [Key, Column("user_permission_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int UserPermissionId { get; set; }

    [Column("user_id")] public int UserId { get; set; }
    [Column("permission_id")] public int PermissionId { get; set; }
    [Column("type")] public sbyte Type { get; set; }
}

[Table("upms_user_role")]
public class UpmsUserRole
{
    [Key, Column("user_role_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int UserRoleId { get; set; }

    [Column("user_id")] public int UserId { get; set; }
    [Column("role_id")] public int? RoleId { get; set; }
}

[Table("upms_log")]
public class UpmsLog
{
    [Key, Column("log_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int LogId { get; set; }

    [Column("description")] public string Description { get; set; }
    [Column("username")] public string Username { get; set; }
    [Column("start_time")] public long? StartTime { get; set; }
    [Column("spend_time")] public int? SpendTime { get; set; }
    [Column("base_path")] public string BasePath { get; set; }
    [Column("uri")] public string Uri { get; set; }
    [Column("url")] public string Url { get; set; }
    [Column("method")] public string Method { get; set; }
    [Column("parameter")] public string Parameter { get; set; }
    [Column("user_agent")] public string UserAgent { get; set; }
    [Column("ip")] public string Ip { get; set; }
    [Column("result")] public string Result { get; set; }
    [Column("permissions")] public string Permissions { get; set; }
}
