using Zheng.Common;

namespace Zheng.Upms;

/// <summary>upms 系统接口结果常量（对应 UpmsResultConstant）</summary>
public static class UpmsResultConstant
{
    public static readonly (int Code, string Message) FAILED = (0, "failed");
    public static readonly (int Code, string Message) SUCCESS = (1, "success");
    public static readonly (int Code, string Message) INVALID_LENGTH = (10001, "Invalid length");
    public static readonly (int Code, string Message) EMPTY_USERNAME = (10101, "Username cannot be empty");
    public static readonly (int Code, string Message) EMPTY_PASSWORD = (10102, "Password cannot be empty");
    public static readonly (int Code, string Message) INVALID_USERNAME = (10103, "Account does not exist");
    public static readonly (int Code, string Message) INVALID_PASSWORD = (10104, "Password error");
    public static readonly (int Code, string Message) INVALID_ACCOUNT = (10105, "Invalid account");
}

/// <summary>对应 UpmsResult</summary>
public class UpmsResult : BaseResult
{
    public UpmsResult((int Code, string Message) constant, object data)
        : base(constant.Code, constant.Message, data)
    {
    }
}
