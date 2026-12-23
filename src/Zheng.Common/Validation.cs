namespace Zheng.Common;

/// <summary>
/// 校验错误项（对应 FluentValidator ValidationError）
/// </summary>
public class ValidationErrorItem
{
    public int ErrorCode { get; set; } = -1;
    public string Field { get; set; }
    public string Message { get; set; }
    public object InvalidValue { get; set; }
}

/// <summary>
/// 轻量级校验器，对应 zheng-common 的 FluentValidator 用法
/// </summary>
public class Validator
{
    public List<ValidationErrorItem> Errors { get; } = new();
    public bool IsSuccess => Errors.Count == 0;

    public Validator Length(string value, int min, int max, string fieldName)
    {
        if (value == null || value.Length > max || value.Length < min)
        {
            Errors.Add(new ValidationErrorItem
            {
                Field = fieldName,
                InvalidValue = value,
                Message = $"{fieldName}长度必须介于{min}~{max}之间！"
            });
        }
        return this;
    }

    public Validator NotNull(string value, string fieldName)
    {
        if (value == null)
        {
            Errors.Add(new ValidationErrorItem
            {
                Field = fieldName,
                InvalidValue = value,
                Message = $"{fieldName}不能为空！"
            });
        }
        return this;
    }
}
