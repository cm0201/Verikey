using AwAUI.UI;
using Verikey.Core.Totp;

namespace Verikey.App;

/// <summary>
/// 条目的界面视图模型。验证码与倒计时各自持有状态，
/// 每秒由 <see cref="AppStore"/> 统一刷新，避免整棵组件树重建。
/// </summary>
public sealed class EntryItem
{
    /// <summary>条目唯一标识。</summary>
    public required string Id { get; init; }

    /// <summary>展示标题。</summary>
    public required string Title { get; init; }

    /// <summary>账户名。</summary>
    public required string AccountName { get; init; }

    /// <summary>签发方。</summary>
    public string Issuer { get; init; } = string.Empty;

    /// <summary>密钥明文。</summary>
    public required byte[] Secret { get; init; }

    /// <summary>哈希算法。</summary>
    public required TotpAlgorithm Algorithm { get; init; }

    /// <summary>验证码位数。</summary>
    public required int Digits { get; init; }

    /// <summary>周期（秒）。</summary>
    public required int Period { get; init; }

    /// <summary>当前验证码。</summary>
    public State<string> Code { get; } = new(string.Empty);

    /// <summary>当前周期剩余秒数。</summary>
    public State<int> Remaining { get; } = new(0);

    /// <summary>周期进度（0 表示刚过起点）。</summary>
    public State<double> Progress { get; } = new(0);

    /// <summary>是否处于临近过期状态（剩余不超过 5 秒）。</summary>
    public State<bool> IsUrgent { get; } = new(false);

    /// <summary>按当前时间刷新验证码与倒计时。</summary>
    public void Refresh(long unixSeconds)
    {
        Code.Value = TotpGenerator.Generate(Secret, Algorithm, Digits, Period, unixSeconds);
        int remaining = TotpGenerator.RemainingSeconds(Period, unixSeconds);
        Remaining.Value = remaining;
        Progress.Value = TotpGenerator.Progress(Period, unixSeconds);
        IsUrgent.Value = remaining <= 5;
    }

    /// <summary>按位数格式化验证码：6 位显示为 xxx xxx，8 位显示为 xxxx xxxx。</summary>
    public string FormatCode() => FormatCode(Code.Value, Digits);

    /// <summary>按位数格式化给定验证码，便于在定时回调中避免订阅状态。</summary>
    public static string FormatCode(string code, int digits) => digits switch
    {
        6 => code.Length == 6 ? $"{code[..3]} {code[3..]}" : code,
        8 => code.Length == 8 ? $"{code[..4]} {code[4..]}" : code,
        _ => code,
    };
}
