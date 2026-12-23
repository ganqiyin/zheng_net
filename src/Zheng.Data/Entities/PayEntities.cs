using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Zheng.Data.Entities;

// 对应 zheng-pay-dao 的 9 张表模型

[Table("pay_in_order")]
public class PayInOrder
{
    [Key, Column("pay_in_order_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int PayInOrderId { get; set; }

    [Column("pay_vendor_id")] public int? PayVendorId { get; set; }
    [Column("pay_mch_id")] public int? PayMchId { get; set; }
    [Column("amount")] public decimal Amount { get; set; }
    [Column("status")] public sbyte Status { get; set; }
    [Column("ctime")] public long Ctime { get; set; }
}

[Table("pay_in_order_detail")]
public class PayInOrderDetail
{
    [Key, Column("pay_in_order_detail_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int PayInOrderDetailId { get; set; }

    [Column("pay_in_order_id")] public int? PayInOrderId { get; set; }
    [Column("product_id")] public string ProductId { get; set; }
    [Column("product_name")] public string ProductName { get; set; }
    [Column("product_price")] public decimal? ProductPrice { get; set; }
    [Column("product_count")] public int? ProductCount { get; set; }
    [Column("remark")] public string Remark { get; set; }
}

[Table("pay_mch")]
public class PayMch
{
    [Key, Column("pay_mch_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int PayMchId { get; set; }

    [Column("mch_id")] public string MchId { get; set; }
    [Column("name")] public string Name { get; set; }
    [Column("reqKey")] public string ReqKey { get; set; }
    [Column("resKey")] public string ResKey { get; set; }
}

[Table("pay_out_order")]
public class PayOutOrder
{
    [Key, Column("pay_out_order_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int PayOutOrderId { get; set; }

    [Column("pay_mch_id")] public int? PayMchId { get; set; }
    [Column("pay_vendor_id")] public int? PayVendorId { get; set; }
    [Column("amount")] public decimal Amount { get; set; }
    [Column("status")] public sbyte Status { get; set; }
    [Column("ctime")] public long Ctime { get; set; }
}

[Table("pay_out_order_detail")]
public class PayOutOrderDetail
{
    [Key, Column("pay_out_order_detail_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int PayOutOrderDetailId { get; set; }

    [Column("pay_out_order_id")] public int? PayOutOrderId { get; set; }
    [Column("remark")] public string Remark { get; set; }
}

[Table("pay_pay")]
public class PayPay
{
    [Key, Column("pay_pay_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int PayPayId { get; set; }

    [Column("pay_type_id")] public int? PayTypeId { get; set; }
    [Column("param")] public string Param { get; set; }
}

[Table("pay_type")]
public class PayType
{
    [Key, Column("pay_type_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int PayTypeId { get; set; }

    [Column("pay_vendor_id")] public int? PayVendorId { get; set; }
    [Column("pay_mch_id")] public int? PayMchId { get; set; }
}

[Table("pay_vendor")]
public class PayVendor
{
    [Key, Column("pay_vendor_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int PayVendorId { get; set; }

    [Column("name")] public string Name { get; set; }
    [Column("appid")] public string Appid { get; set; }
    [Column("appsecret")] public string Appsecret { get; set; }
    [Column("config")] public string Config { get; set; }
}

[Table("pay_vest")]
public class PayVest
{
    [Key, Column("pay_vest_id"), DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int PayVestId { get; set; }

    [Column("pay_type_id")] public int? PayTypeId { get; set; }
    [Column("prefix")] public string Prefix { get; set; }
    [Column("param")] public string Param { get; set; }
}
