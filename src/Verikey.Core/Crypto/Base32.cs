using System.Text;

namespace Verikey.Core.Crypto;

/// <summary>
/// RFC 4648 标准 Base32 编解码（字母表 A-Z2-7）。
/// 解码采取宽容策略：忽略空白、连字符与 padding，自动转大写。
/// </summary>
public static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>编码为 Base32；<paramref name="padding"/> 为 false 时不补 <c>=</c>。</summary>
    public static string Encode(ReadOnlySpan<byte> data, bool padding = false)
    {
        if (data.Length == 0)
        {
            return string.Empty;
        }

        StringBuilder sb = new((data.Length + 4) / 5 * 8);
        int buffer = 0;
        int bitsLeft = 0;

        foreach (byte b in data)
        {
            buffer = (buffer << 8) | b;
            bitsLeft += 8;
            while (bitsLeft >= 5)
            {
                bitsLeft -= 5;
                sb.Append(Alphabet[(buffer >> bitsLeft) & 0x1F]);
            }
        }

        if (bitsLeft > 0)
        {
            sb.Append(Alphabet[(buffer << (5 - bitsLeft)) & 0x1F]);
        }

        if (padding)
        {
            while (sb.Length % 8 != 0)
            {
                sb.Append('=');
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// 解码 Base32 字符串。忽略空白、连字符与 <c>=</c> padding，非法字符抛 <see cref="FormatException"/>。
    /// </summary>
    public static byte[] Decode(string input)
    {
        ArgumentNullException.ThrowIfNull(input);

        StringBuilder cleaned = new(input.Length);
        foreach (char raw in input)
        {
            if (char.IsWhiteSpace(raw) || raw == '-' || raw == '=')
            {
                continue;
            }

            cleaned.Append(char.ToUpperInvariant(raw));
        }

        string text = cleaned.ToString();
        byte[] result = new byte[(text.Length * 5) / 8];
        int buffer = 0;
        int bitsLeft = 0;
        int pos = 0;

        foreach (char c in text)
        {
            int index = Alphabet.IndexOf(c);
            if (index < 0)
            {
                throw new FormatException($"非法 Base32 字符: {c}");
            }

            buffer = (buffer << 5) | index;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                bitsLeft -= 8;
                result[pos++] = (byte)((buffer >> bitsLeft) & 0xFF);
            }
        }

        return result;
    }
}
