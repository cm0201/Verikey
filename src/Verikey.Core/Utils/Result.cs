namespace Verikey.Core.Utils;

/// <summary>带错误信息的操作结果。</summary>
/// <typeparam name="T">成功时的值类型。</typeparam>
public sealed class Result<T>
{
    private Result(bool isSuccess, T? value, string? error)
    {
        IsSuccess = isSuccess;
        Value = value;
        Error = error;
    }

    /// <summary>是否成功。</summary>
    public bool IsSuccess { get; }

    /// <summary>成功时的值；失败时为默认值。</summary>
    public T? Value { get; }

    /// <summary>失败时的错误描述；成功时为 null。</summary>
    public string? Error { get; }

    /// <summary>创建成功结果。</summary>
    public static Result<T> Ok(T value) => new(true, value, null);

    /// <summary>创建失败结果。</summary>
    public static Result<T> Fail(string error) => new(false, default, error);

    /// <summary>尝试获取成功时的值。</summary>
    public bool TryGetValue(out T value)
    {
        value = Value!;
        return IsSuccess;
    }
}
