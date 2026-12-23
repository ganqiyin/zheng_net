using Zheng.Common;

namespace Zheng.Cms;

/// <summary>cms 系统接口结果常量（对应 CmsResultConstant）</summary>
public static class CmsResultConstant
{
    public static readonly (int Code, string Message) FAILED = (0, "failed");
    public static readonly (int Code, string Message) SUCCESS = (1, "success");
    public static readonly (int Code, string Message) FILE_TYPE_ERROR = (20001, "File type not supported!");
    public static readonly (int Code, string Message) INVALID_LENGTH = (20002, "Invalid length");
    public static readonly (int Code, string Message) INVALID_PARAMETER = (20003, "Invalid parameter");
}

public class CmsResult : BaseResult
{
    public CmsResult((int Code, string Message) constant, object data)
        : base(constant.Code, constant.Message, data)
    {
    }
}
