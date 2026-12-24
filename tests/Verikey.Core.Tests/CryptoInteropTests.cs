using System.Text;
using System.Text.Json;
using Verikey.Core.Crypto;
using Verikey.Core.Totp;
using Xunit;

namespace Verikey.Core.Tests;

/// <summary>
/// 跨语言互操作测试：逐条比对 C# 实现与 Flutter 原版（Dart）实现的输出。
/// </summary>
public class CryptoInteropTests
{
    private static byte[] FromHex(string hex) => Hex.FromHex(hex);

    [Fact]
    public void Sm3_与原版一致()
    {
        JsonElement vector = InteropVectors.Get("sm3");
        byte[] input = FromHex(InteropVectors.String(vector, "input"));

        Assert.Equal(InteropVectors.String(vector, "digest"), Hex.ToHex(Sm3.Digest(input)));
    }

    [Fact]
    public void Sm3_符合GB_T标准向量()
    {
        // GB/T 32905-2016 附录 A：输入 "abc"
        Assert.Equal(
            "66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0",
            Hex.ToHex(Sm3.Digest(Encoding.UTF8.GetBytes("abc"))));
    }

    [Fact]
    public void HmacSm3_与原版一致()
    {
        JsonElement vector = InteropVectors.Get("sm3Hmac");
        byte[] key = FromHex(InteropVectors.String(vector, "key"));
        byte[] data = FromHex(InteropVectors.String(vector, "data"));

        Assert.Equal(InteropVectors.String(vector, "mac"), Hex.ToHex(Sm3.Hmac(key, data)));
    }

    [Fact]
    public void HkdfSm3_与原版一致()
    {
        JsonElement vector = InteropVectors.Get("hkdfSm3");
        byte[] ikm = FromHex(InteropVectors.String(vector, "ikm"));
        byte[] salt = FromHex(InteropVectors.String(vector, "salt"));
        byte[] info = FromHex(InteropVectors.String(vector, "info"));
        int length = InteropVectors.Int(vector, "length");

        Assert.Equal(
            InteropVectors.String(vector, "output"),
            Hex.ToHex(HkdfSm3.Derive(ikm, salt, info, length)));
    }

    [Fact]
    public void Sm4CtrHmacSm3_与原版一致()
    {
        JsonElement vector = InteropVectors.Get("sm4CtrHmacSm3");
        byte[] key = FromHex(InteropVectors.String(vector, "key"));
        byte[] macKey = FromHex(InteropVectors.String(vector, "macKey"));
        byte[] nonce = FromHex(InteropVectors.String(vector, "nonce"));
        byte[] aad = FromHex(InteropVectors.String(vector, "aad"));
        byte[] plaintext = FromHex(InteropVectors.String(vector, "plaintext"));

        Sm4CtrHmacBlob blob = Sm4CtrHmacSm3.Encrypt(key, macKey, plaintext, aad, nonce);

        Assert.Equal(InteropVectors.String(vector, "ciphertext"), Hex.ToHex(blob.Ciphertext));
        Assert.Equal(InteropVectors.String(vector, "mac"), Hex.ToHex(blob.Mac));

        // 原版密文必须能被 C# 端解回原文
        byte[] decrypted = Sm4CtrHmacSm3.Decrypt(
            key,
            macKey,
            nonce,
            blob.Ciphertext,
            blob.Mac,
            aad);
        Assert.Equal(plaintext, decrypted);
    }

    [Fact]
    public void Sm4CtrHmacSm3_能解开原版密文()
    {
        JsonElement vector = InteropVectors.Get("sm4CtrHmacSm3");
        byte[] key = FromHex(InteropVectors.String(vector, "key"));
        byte[] macKey = FromHex(InteropVectors.String(vector, "macKey"));
        byte[] nonce = FromHex(InteropVectors.String(vector, "nonce"));
        byte[] aad = FromHex(InteropVectors.String(vector, "aad"));
        byte[] ciphertext = FromHex(InteropVectors.String(vector, "ciphertext"));
        byte[] mac = FromHex(InteropVectors.String(vector, "mac"));
        byte[] expected = FromHex(InteropVectors.String(vector, "plaintext"));

        Assert.Equal(expected, Sm4CtrHmacSm3.Decrypt(key, macKey, nonce, ciphertext, mac, aad));
    }

    [Fact]
    public void Sm4CtrHmacSm3_密文被篡改时验签失败()
    {
        JsonElement vector = InteropVectors.Get("sm4CtrHmacSm3");
        byte[] key = FromHex(InteropVectors.String(vector, "key"));
        byte[] macKey = FromHex(InteropVectors.String(vector, "macKey"));
        byte[] nonce = FromHex(InteropVectors.String(vector, "nonce"));
        byte[] aad = FromHex(InteropVectors.String(vector, "aad"));
        byte[] ciphertext = FromHex(InteropVectors.String(vector, "ciphertext"));
        byte[] mac = FromHex(InteropVectors.String(vector, "mac"));

        ciphertext[0] ^= 0xFF;

        Assert.Throws<System.Security.Cryptography.CryptographicException>(() =>
            Sm4CtrHmacSm3.Decrypt(key, macKey, nonce, ciphertext, mac, aad));
    }

    [Theory]
    [InlineData("aeadWrapV3", "wrap")]
    [InlineData("aeadBackupV3", "backup")]
    public void SmAead_与原版一致(string vectorName, string namespaceKind)
    {
        JsonElement vector = InteropVectors.Get(vectorName);
        byte[] masterKey = FromHex(InteropVectors.String(vector, "masterKey"));
        byte[] nonce = FromHex(InteropVectors.String(vector, "nonce"));
        byte[] expectedCiphertext = FromHex(InteropVectors.String(vector, "ciphertext"));
        byte[] expectedMac = FromHex(InteropVectors.String(vector, "mac"));

        // 明文从原版密文反解出来，再用同一 nonce 重加密比对。
        byte[] aad = namespaceKind == "backup" ? AadNamespace.BackupV3Bytes : AadNamespace.WrapV3Bytes;
        byte[] plaintext = SmAead.Decrypt(masterKey, nonce, expectedCiphertext, expectedMac, aad);

        Sm4CtrHmacBlob blob = SmAead.Encrypt(masterKey, plaintext, aad, nonce);

        Assert.Equal(expectedCiphertext, blob.Ciphertext);
        Assert.Equal(expectedMac, blob.Mac);
    }

    [Fact]
    public void SmAead_条目AAD使用Utf16编码()
    {
        JsonElement vector = InteropVectors.Get("aeadEntry");
        byte[] masterKey = FromHex(InteropVectors.String(vector, "masterKey"));
        string entryId = InteropVectors.String(vector, "entryId");
        byte[] nonce = FromHex(InteropVectors.String(vector, "nonce"));
        byte[] expectedCiphertext = FromHex(InteropVectors.String(vector, "ciphertext"));
        byte[] expectedMac = FromHex(InteropVectors.String(vector, "mac"));

        byte[] aad = AadNamespace.EntryId(entryId);
        byte[] plaintext = SmAead.Decrypt(masterKey, nonce, expectedCiphertext, expectedMac, aad);

        Sm4CtrHmacBlob blob = SmAead.Encrypt(masterKey, plaintext, aad, nonce);

        Assert.Equal(expectedCiphertext, blob.Ciphertext);
        Assert.Equal(expectedMac, blob.Mac);
    }

    [Fact]
    public void SmAead_不同命名空间派生不同子密钥()
    {
        byte[] masterKey = SecureRandom.Bytes(32);
        byte[] plaintext = Encoding.UTF8.GetBytes("同名空间隔离检查");

        Sm4CtrHmacBlob wrap = SmAead.Encrypt(masterKey, plaintext, AadNamespace.WrapV3Bytes);
        Sm4CtrHmacBlob backup = SmAead.Encrypt(masterKey, plaintext, AadNamespace.BackupV3Bytes);

        Assert.NotEqual(wrap.Ciphertext, backup.Ciphertext);
    }

    [Fact]
    public void Base32_与原版一致()
    {
        JsonElement vector = InteropVectors.Get("base32");
        byte[] input = FromHex(InteropVectors.String(vector, "input"));

        Assert.Equal(InteropVectors.String(vector, "encoded"), Base32.Encode(input));
        Assert.Equal(
            InteropVectors.String(vector, "decoded"),
            Hex.ToHex(Base32.Decode(InteropVectors.String(vector, "encoded"))));
    }

    [Fact]
    public void Base32_解码宽容空白与连字符()
    {
        byte[] expected = FromHex("0102030405060708090a0b0c0d0e0f10");
        Assert.Equal(expected, Base32.Decode("AEBAGBAF AYDQ-QCIKBMGA2DQPCA"));
    }

    [Fact]
    public void Argon2id_与原版一致()
    {
        JsonElement vector = InteropVectors.Get("argon2id");
        byte[] salt = FromHex(InteropVectors.String(vector, "salt"));
        byte[] password = Encoding.UTF8.GetBytes(InteropVectors.String(vector, "password"));

        Argon2Params parameters = new(
            InteropVectors.Int(vector, "memoryKb"),
            InteropVectors.Int(vector, "iterations"),
            InteropVectors.Int(vector, "parallelism"),
            InteropVectors.Int(vector, "hashLength"));

        byte[] derived = Argon2Id.Derive(password, salt, parameters);

        Assert.Equal(InteropVectors.String(vector, "derived"), Hex.ToHex(derived));
    }

    [Fact]
    public void Totp_与原版一致且符合Rfc6238()
    {
        JsonElement vector = InteropVectors.Get("totp");
        byte[] secret = Base32.Decode(InteropVectors.String(vector, "secretBase32"));
        int digits = InteropVectors.Int(vector, "digits");

        foreach (JsonElement item in vector.GetProperty("codes").EnumerateArray())
        {
            long unixSeconds = item.GetProperty("unixSeconds").GetInt64();
            string expected = item.GetProperty("code").GetString()!;

            Assert.Equal(
                expected,
                TotpGenerator.Generate(secret, TotpAlgorithm.Sha1, digits, 30, unixSeconds));
        }
    }

    [Fact]
    public void Totp_剩余秒数计算与原版一致()
    {
        // 周期边界处剩余秒数应为 period，而非 0
        Assert.Equal(30, TotpGenerator.RemainingSeconds(30, 60));
        Assert.Equal(1, TotpGenerator.RemainingSeconds(30, 89));
        Assert.Equal(30, TotpGenerator.RemainingSeconds(30, 90));
        Assert.Equal(0, TotpGenerator.ElapsedSeconds(30, 90));
    }

    [Fact]
    public void OtpAuth_解析与原版一致()
    {
        JsonElement vector = InteropVectors.Get("otpauth");
        OtpAuthData parsed = OtpAuthUri.Parse(InteropVectors.String(vector, "uri"));

        Assert.Equal(InteropVectors.String(vector, "type"), parsed.Type.ToString().ToLowerInvariant());
        Assert.Equal(InteropVectors.String(vector, "issuer"), parsed.Issuer);
        Assert.Equal(InteropVectors.String(vector, "accountName"), parsed.AccountName);
        Assert.Equal(InteropVectors.String(vector, "secretBase32"), Base32.Encode(parsed.Secret));
        Assert.Equal(InteropVectors.String(vector, "algorithm"), OtpAuthData.AlgorithmLabel(parsed.Algorithm));
        Assert.Equal(InteropVectors.Int(vector, "digits"), parsed.Digits);
        Assert.Equal(InteropVectors.Int(vector, "period"), parsed.Period);
    }

    [Fact]
    public void OtpAuth_生成的Uri与原版一致()
    {
        JsonElement vector = InteropVectors.Get("otpauth");
        OtpAuthData parsed = OtpAuthUri.Parse(InteropVectors.String(vector, "uri"));

        Assert.Equal(InteropVectors.String(vector, "roundTripUri"), parsed.ToUri());
    }

    [Fact]
    public void OtpAuth_拒绝非法输入()
    {
        Assert.Throws<FormatException>(() => OtpAuthUri.Parse("https://example.com"));
        Assert.Throws<FormatException>(() => OtpAuthUri.Parse("otpauth://hotp/a?secret=JBSWY3DPEHPK3PXP"));
        Assert.Throws<FormatException>(() => OtpAuthUri.Parse("otpauth://totp/a?issuer=x"));
        Assert.Throws<FormatException>(() => OtpAuthUri.Parse("otpauth://totp/a?secret=JBSWY3DPEHPK3PXP&digits=7"));
        Assert.Throws<FormatException>(() => OtpAuthUri.Parse("otpauth://totp/a?secret=JBSWY3DPEHPK3PXP&period=0"));
        Assert.Throws<FormatException>(() => OtpAuthUri.Parse("otpauth://totp/a?secret=JBSWY3DPEHPK3PXP&algorithm=MD5"));
    }
}
