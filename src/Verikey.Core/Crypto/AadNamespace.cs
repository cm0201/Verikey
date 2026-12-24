namespace Verikey.Core.Crypto;

/// <summary>
/// AAD 命名空间。不同命名空间派生出的子密钥完全不同，密文互不通用，
/// 改命名空间等价于升级算法版本。
/// </summary>
/// <remarks>
/// 编码必须与 Flutter 原版逐字节一致，否则旧数据无法解密。
/// 原版使用 Dart 的 <c>String.codeUnits</c> 构造字节数组，即「取每个字符的
/// UTF-16 码元并截断为 1 字节」。命名空间与条目 id 均为 ASCII 字符，
/// 因此该截断结果等同 UTF-8 字节；此处的实现保留同样的截断语义，
/// 以便将来出现非 ASCII 输入时依然与原版一致。
/// </remarks>
public static class AadNamespace
{
    /// <summary>KEK wrap DEK 的命名空间。</summary>
    public const string WrapV3 = "wrap-v3";

    /// <summary>DEK 校验 token 的命名空间。</summary>
    public const string VerifierV2 = "verifier-v2";

    /// <summary>debug 通道 wrap DEK 的命名空间。</summary>
    public const string DebugWrapV1 = "debug-wrap-v1";

    /// <summary>备份信封的命名空间。</summary>
    public const string BackupV3 = "backup-v3";

    /// <summary>KEK wrap DEK 的 AAD 字节。</summary>
    public static byte[] WrapV3Bytes => TruncatedCodeUnits(WrapV3);

    /// <summary>DEK 校验 token 的 AAD 字节。</summary>
    public static byte[] VerifierV2Bytes => TruncatedCodeUnits(VerifierV2);

    /// <summary>debug 通道的 AAD 字节。</summary>
    public static byte[] DebugWrapV1Bytes => TruncatedCodeUnits(DebugWrapV1);

    /// <summary>备份信封的 AAD 字节。</summary>
    public static byte[] BackupV3Bytes => TruncatedCodeUnits(BackupV3);

    /// <summary>条目 id 的 AAD 字节。</summary>
    public static byte[] EntryId(string entryId)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        return TruncatedCodeUnits(entryId);
    }

    /// <summary>
    /// 按 Dart <c>codeUnits</c> 语义把字符串转成字节：逐字符取 UTF-16 码元并截断为 1 字节。
    /// </summary>
    public static byte[] TruncatedCodeUnits(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        byte[] result = new byte[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            result[i] = (byte)(text[i] & 0xFF);
        }

        return result;
    }
}
