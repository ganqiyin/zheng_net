using Microsoft.EntityFrameworkCore;
using Zheng.Data.Entities;

namespace Zheng.Data;

/// <summary>
/// 全模块数据上下文，对应 zheng 项目的 36 张数据表
/// （MyBatis Mapper + Example 查询条件在 .NET 端以 EF Core LINQ 替代）
/// </summary>
public class ZhengDbContext : DbContext
{
    public ZhengDbContext(DbContextOptions<ZhengDbContext> options) : base(options)
    {
    }

    // UPMS
    public DbSet<UpmsUser> UpmsUsers => Set<UpmsUser>();
    public DbSet<UpmsRole> UpmsRoles => Set<UpmsRole>();
    public DbSet<UpmsPermission> UpmsPermissions => Set<UpmsPermission>();
    public DbSet<UpmsSystem> UpmsSystems => Set<UpmsSystem>();
    public DbSet<UpmsOrganization> UpmsOrganizations => Set<UpmsOrganization>();
    public DbSet<UpmsRolePermission> UpmsRolePermissions => Set<UpmsRolePermission>();
    public DbSet<UpmsUserOrganization> UpmsUserOrganizations => Set<UpmsUserOrganization>();
    public DbSet<UpmsUserPermission> UpmsUserPermissions => Set<UpmsUserPermission>();
    public DbSet<UpmsUserRole> UpmsUserRoles => Set<UpmsUserRole>();
    public DbSet<UpmsLog> UpmsLogs => Set<UpmsLog>();

    // CMS
    public DbSet<CmsArticle> CmsArticles => Set<CmsArticle>();
    public DbSet<CmsArticleCategory> CmsArticleCategories => Set<CmsArticleCategory>();
    public DbSet<CmsArticleTag> CmsArticleTags => Set<CmsArticleTag>();
    public DbSet<CmsCategory> CmsCategories => Set<CmsCategory>();
    public DbSet<CmsCategoryTag> CmsCategoryTags => Set<CmsCategoryTag>();
    public DbSet<CmsComment> CmsComments => Set<CmsComment>();
    public DbSet<CmsMenu> CmsMenus => Set<CmsMenu>();
    public DbSet<CmsPage> CmsPages => Set<CmsPage>();
    public DbSet<CmsSetting> CmsSettings => Set<CmsSetting>();
    public DbSet<CmsSystem> CmsSystems => Set<CmsSystem>();
    public DbSet<CmsTag> CmsTags => Set<CmsTag>();
    public DbSet<CmsTopic> CmsTopics => Set<CmsTopic>();

    // UCENTER
    public DbSet<UcenterOauth> UcenterOauths => Set<UcenterOauth>();
    public DbSet<UcenterUser> UcenterUsers => Set<UcenterUser>();
    public DbSet<UcenterUserDetails> UcenterUserDetails => Set<UcenterUserDetails>();
    public DbSet<UcenterUserLog> UcenterUserLogs => Set<UcenterUserLog>();
    public DbSet<UcenterUserOauth> UcenterUserOauths => Set<UcenterUserOauth>();

    // PAY
    public DbSet<PayInOrder> PayInOrders => Set<PayInOrder>();
    public DbSet<PayInOrderDetail> PayInOrderDetails => Set<PayInOrderDetail>();
    public DbSet<PayMch> PayMchs => Set<PayMch>();
    public DbSet<PayOutOrder> PayOutOrders => Set<PayOutOrder>();
    public DbSet<PayOutOrderDetail> PayOutOrderDetails => Set<PayOutOrderDetail>();
    public DbSet<PayPay> PayPays => Set<PayPay>();
    public DbSet<PayType> PayTypes => Set<PayType>();
    public DbSet<PayVendor> PayVendors => Set<PayVendor>();
    public DbSet<PayVest> PayVests => Set<PayVest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // 金额精度与原始 DDL 保持一致：decimal(10,0)
        modelBuilder.Entity<PayInOrder>().Property(x => x.Amount).HasPrecision(10, 0);
        modelBuilder.Entity<PayInOrderDetail>().Property(x => x.ProductPrice).HasPrecision(10, 0);
        modelBuilder.Entity<PayOutOrder>().Property(x => x.Amount).HasPrecision(10, 0);

        // ucenter 时间字段
        modelBuilder.Entity<UcenterUser>().Property(x => x.CreateTime).HasDefaultValueSql("CURRENT_TIMESTAMP");
        modelBuilder.Entity<UcenterUserLog>().Property(x => x.CreateTime).HasDefaultValueSql("CURRENT_TIMESTAMP");
        modelBuilder.Entity<UcenterUserOauth>().Property(x => x.CreateTime).HasDefaultValueSql("CURRENT_TIMESTAMP");
    }
}
