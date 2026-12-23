using Zheng.Common;
using Zheng.Data;
using Zheng.Data.Entities;

namespace Zheng.Pay;

public static class PayConstant
{
    public const string SUCCESS = "success";
    public const string FAILED = "failed";
}

public static class PayResultConstant
{
    public static readonly (int Code, string Message) FAILED = (0, "failed");
    public static readonly (int Code, string Message) SUCCESS = (1, "success");
}

public class PayResult : BaseResult
{
    public PayResult((int Code, string Message) constant, object data) : base(constant.Code, constant.Message, data) { }
    public PayResult(int code, string message, object data) : base(code, message, data) { }
}

public class PayInOrderService : BaseService<PayInOrder>
{
    public PayInOrderService(ZhengDbContext db) : base(db) { }
}
public class PayInOrderDetailService : BaseService<PayInOrderDetail>
{
    public PayInOrderDetailService(ZhengDbContext db) : base(db) { }
}
public class PayMchService : BaseService<PayMch>
{
    public PayMchService(ZhengDbContext db) : base(db) { }
}
public class PayOutOrderService : BaseService<PayOutOrder>
{
    public PayOutOrderService(ZhengDbContext db) : base(db) { }
}
public class PayOutOrderDetailService : BaseService<PayOutOrderDetail>
{
    public PayOutOrderDetailService(ZhengDbContext db) : base(db) { }
}
public class PayPayService : BaseService<PayPay>
{
    public PayPayService(ZhengDbContext db) : base(db) { }
}
public class PayTypeService : BaseService<PayType>
{
    public PayTypeService(ZhengDbContext db) : base(db) { }
}
public class PayVendorService : BaseService<PayVendor>
{
    public PayVendorService(ZhengDbContext db) : base(db) { }
}
public class PayVestService : BaseService<PayVest>
{
    public PayVestService(ZhengDbContext db) : base(db) { }
}
