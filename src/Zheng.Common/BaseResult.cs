namespace Zheng.Common;

/// <summary>
/// 统一返回结果类（对应 com.zheng.common.base.BaseResult）
/// code=1 成功，其他为失败
/// </summary>
public class BaseResult
{
    public int Code { get; set; }
    public string Message { get; set; }
    public object Data { get; set; }

    public BaseResult()
    {
    }

    public BaseResult(int code, string message, object data)
    {
        Code = code;
        Message = message;
        Data = data;
    }
}
