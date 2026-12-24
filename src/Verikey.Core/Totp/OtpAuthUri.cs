using System.Text;
using Verikey.Core.Crypto;

namespace Verikey.Core.Totp;

/// <summary>OTP 类型。</summary>
public enum OtpType
{
    /// <summary>基于时间的一次性密码。</summary>
    Totp,

    /// <summary>基于计数器的一次性密码。</summary>
    Hotp,
}

/// <summary>otpauth:// URI 解析结果。</summary>
/// <param name="Type">OTP 类型。</param>
/// <param name="Issuer">签发方。</param>
/// <param name="AccountName">账户名。</param>
/// <param name="Secret">Base32 解码后的密钥字节。</param>
/// <param name="Algorithm">哈希算法。</param>
/// <param name="Digits">验证码位数。</param>
/// <param name="Period">TOTP 周期（秒），HOTP 时为 0。</param>
/// <param name="Counter">HOTP 计数器，TOTP 时为 -1。</param>
public sealed record OtpAuthData(
    OtpType Type,
    string Issuer,
    string AccountName,
    byte[] Secret,
    TotpAlgorithm Algorithm,
    int Digits,
    int Period,
    long Counter)
{
    /// <summary>展示标题：优先签发方，其次账户名。</summary>
    public string DisplayTitle => string.IsNullOrEmpty(Issuer) ? AccountName : Issuer;

    /// <summary>序列化为 otpauth:// URI。</summary>
    public string ToUri()
    {
        StringBuilder label = new();
        if (!string.IsNullOrEmpty(Issuer))
        {
            label.Append(Uri.EscapeDataString(Issuer)).Append(':');
        }

        label.Append(Uri.EscapeDataString(AccountName));

        List<string> query =
        [
            "secret=" + Uri.EscapeDataString(Base32.Encode(Secret)),
            "algorithm=" + AlgorithmLabel(Algorithm),
            "digits=" + Digits.ToString(),
        ];

        if (!string.IsNullOrEmpty(Issuer))
        {
            query.Add("issuer=" + Uri.EscapeDataString(Issuer));
        }

        if (Type == OtpType.Totp)
        {
            query.Add("period=" + Period.ToString());
        }
        else
        {
            query.Add("counter=" + Counter.ToString());
        }

        string scheme = Type == OtpType.Totp ? "totp" : "hotp";
        return $"otpauth://{scheme}/{label}?{string.Join('&', query)}";
    }

    /// <summary>算法对应的标准标签。</summary>
    public static string AlgorithmLabel(TotpAlgorithm algorithm) => algorithm switch
    {
        TotpAlgorithm.Sha1 => "SHA1",
        TotpAlgorithm.Sha256 => "SHA256",
        TotpAlgorithm.Sha512 => "SHA512",
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, "不支持的 TOTP 算法"),
    };

    /// <summary>按标签解析算法标签。</summary>
    public static TotpAlgorithm ParseAlgorithmLabel(string label)
    {
        string normalized = label.Trim().ToUpperInvariant();
        return normalized switch
        {
            "SHA1" => TotpAlgorithm.Sha1,
            "SHA256" => TotpAlgorithm.Sha256,
            "SHA512" => TotpAlgorithm.Sha512,
            _ => throw new FormatException("不支持的 algorithm"),
        };
    }
}

/// <summary>otpauth:// URI 解析与生成。</summary>
public static class OtpAuthUri
{
    private const int MinPeriod = 1;
    private const int MaxPeriod = 600;

    /// <summary>解析 otpauth:// URI。</summary>
    /// <exception cref="FormatException">格式不合法。</exception>
    public static OtpAuthData Parse(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);

        if (!Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed))
        {
            throw new FormatException("二维码内容格式不支持");
        }

        if (!string.Equals(parsed.Scheme, "otpauth", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("二维码内容格式不支持");
        }

        string host = parsed.Host.ToLowerInvariant();
        OtpType type = host switch
        {
            "totp" => OtpType.Totp,
            "hotp" => OtpType.Hotp,
            _ => throw new FormatException($"二维码类型不支持: {host}"),
        };

        string label = ExtractLabel(parsed);
        (string labelIssuer, string accountName) = SplitLabel(label);

        Dictionary<string, string> query = ParseQuery(parsed.Query);

        // query 参数 issuer 优先于 label 前缀
        string issuer = query.TryGetValue("issuer", out string? queryIssuer) && !string.IsNullOrEmpty(queryIssuer)
            ? queryIssuer
            : labelIssuer;

        if (!query.TryGetValue("secret", out string? secretText) || string.IsNullOrEmpty(secretText))
        {
            throw new FormatException("缺少 secret 参数");
        }

        byte[] secret;
        try
        {
            secret = Base32.Decode(secretText);
        }
        catch (FormatException ex)
        {
            throw new FormatException($"secret 不是合法的 Base32: {ex.Message}", ex);
        }

        TotpAlgorithm algorithm = TotpAlgorithm.Sha1;
        if (query.TryGetValue("algorithm", out string? algorithmText) && !string.IsNullOrEmpty(algorithmText))
        {
            algorithm = OtpAuthData.ParseAlgorithmLabel(algorithmText);
        }

        int digits = TotpGenerator.DefaultDigits;
        if (query.TryGetValue("digits", out string? digitsText) && !string.IsNullOrEmpty(digitsText))
        {
            if (!int.TryParse(digitsText, out digits))
            {
                throw new FormatException($"digits 必须是 6 或 8，实际为 {digitsText}");
            }

            if (digits is not (6 or 8))
            {
                throw new FormatException($"digits 必须是 6 或 8，实际为 {digits}");
            }
        }

        int period = TotpGenerator.DefaultPeriod;
        if (type == OtpType.Totp
            && query.TryGetValue("period", out string? periodText)
            && !string.IsNullOrEmpty(periodText))
        {
            if (!int.TryParse(periodText, out period) || period < MinPeriod || period > MaxPeriod)
            {
                throw new FormatException($"period 必须在 {MinPeriod}..{MaxPeriod} 之间，实际为 {periodText}");
            }
        }

        long counter = -1;
        if (type == OtpType.Hotp)
        {
            if (!query.TryGetValue("counter", out string? counterText)
                || !long.TryParse(counterText, out counter)
                || counter < 0)
            {
                throw new FormatException("hotp 必须有非负 counter");
            }
        }

        return new OtpAuthData(type, issuer, accountName, secret, algorithm, digits, period, counter);
    }

    /// <summary>
    /// 提取 label。Dart 的 <c>pathSegments.join('/')</c> 会先解码再拼接，
    /// 随后 <c>decodeComponent</c> 再解一次，这里保持完全一致的解码次数。
    /// </summary>
    private static string ExtractLabel(Uri uri)
    {
        string rawPath = uri.AbsolutePath;
        string[] segments = rawPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string joined = string.Join('/', segments.Select(Uri.UnescapeDataString));
        return Uri.UnescapeDataString(joined);
    }

    /// <summary>按第一个冒号拆分 label，得到 (issuer, accountName)。</summary>
    private static (string Issuer, string AccountName) SplitLabel(string label)
    {
        int index = label.IndexOf(':', StringComparison.Ordinal);
        if (index < 0)
        {
            return (string.Empty, label);
        }

        return (label[..index], label[(index + 1)..]);
    }

    /// <summary>解析 query string。</summary>
    private static Dictionary<string, string> ParseQuery(string query)
    {
        Dictionary<string, string> result = new(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(query))
        {
            return result;
        }

        foreach (string pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int separator = pair.IndexOf('=', StringComparison.Ordinal);
            string key = separator < 0 ? pair : pair[..separator];
            string value = separator < 0 ? string.Empty : pair[(separator + 1)..];

            key = Uri.UnescapeDataString(key).Replace('+', ' ');
            value = Uri.UnescapeDataString(value).Replace('+', ' ');

            result[key] = value;
        }

        return result;
    }
}
