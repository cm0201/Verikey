using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Verikey.Core.Services;

namespace Verikey.Windows.Services;

/// <summary>
/// Windows 端安全存储。整个键值文件用 DPAPI（CurrentUser）加密后落盘，
/// 只有当前登录用户能解密；文件内按前缀区分字节值与字符串值。
/// </summary>
public sealed class WindowsSecureStorage : ISecureStorage
{
    private const string BytePrefix = "b:";
    private const string StringPrefix = "s:";

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Verikey.Storage.v1");

    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>创建存储。</summary>
    /// <param name="filePath">加密文件路径。</param>
    public WindowsSecureStorage(string filePath)
    {
        _filePath = filePath;
        string? directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    /// <inheritdoc />
    public async Task<byte[]?> GetBytesAsync(string key, CancellationToken cancellationToken = default)
    {
        string? raw = await ReadRawAsync(key, cancellationToken).ConfigureAwait(false);
        if (raw is null || !raw.StartsWith(BytePrefix, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            return Convert.FromBase64String(raw[BytePrefix.Length..]);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task SetBytesAsync(string key, byte[] value, CancellationToken cancellationToken = default)
    {
        await WriteRawAsync(key, BytePrefix + Convert.ToBase64String(value), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<string?> GetStringAsync(string key, CancellationToken cancellationToken = default)
    {
        string? raw = await ReadRawAsync(key, cancellationToken).ConfigureAwait(false);
        if (raw is null || !raw.StartsWith(StringPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        return raw[StringPrefix.Length..];
    }

    /// <inheritdoc />
    public async Task SetStringAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        await WriteRawAsync(key, StringPrefix + value, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Dictionary<string, string> map = Load();
            if (!map.Remove(key))
            {
                return;
            }

            Save(map);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string?> ReadRawAsync(string key, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return Load().TryGetValue(key, out string? value) ? value : null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task WriteRawAsync(string key, string value, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Dictionary<string, string> map = Load();
            map[key] = value;
            Save(map);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>读取并解密整个键值表；文件不存在时返回空表。</summary>
    private Dictionary<string, string> Load()
    {
        if (!File.Exists(_filePath))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        try
        {
            byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(_filePath), Entropy, DataProtectionScope.CurrentUser);
            Dictionary<string, string>? map = JsonSerializer.Deserialize<Dictionary<string, string>>(plain);
            return map is null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(map, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or IOException)
        {
            // 文件损坏或密钥失效时按空表处理，避免整个应用无法启动。
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    /// <summary>加密并原子写回键值表。</summary>
    private void Save(Dictionary<string, string> map)
    {
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(map);
        byte[] cipher = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);

        string temp = _filePath + ".tmp";
        File.WriteAllBytes(temp, cipher);
        File.Move(temp, _filePath, true);
    }
}
