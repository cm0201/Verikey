using System.Text;
using Verikey.Core.Crypto;

namespace Verikey.Core.Data.Backup;

/// <summary>
/// 备份密钥派生。备份统一由应用加密，不需要用户输入备份密码。
/// 密钥为硬编码口令的 SM3 摘要，与主密码完全脱钩。
/// 警告：修改口令会让所有历史备份作废。
/// </summary>
public static class BackupKey
{
    private const string Passphrase = "HUGO.CM";

    /// <summary>派生出的 32 字节备份密钥。</summary>
    public static byte[] Derive() => Sm3.Digest(Encoding.UTF8.GetBytes(Passphrase));

    /// <summary>备份密钥长度（字节）。</summary>
    public const int KeyLength = 32;
}
