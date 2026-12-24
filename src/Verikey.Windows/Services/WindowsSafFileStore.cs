using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AwAUI.Platform;
using Verikey.Core.Crypto;
using Verikey.Core.Data.Backup;

namespace Verikey.Windows.Services;

/// <summary>
/// Windows 端文件存储。用系统文件夹选择器挑目录，之后直接以本地路径读写，
/// 目录语义与 Android SAF 的 treeUri 等价。
/// </summary>
public sealed class WindowsSafFileStore : ISafFileStore
{
    private const string ProbeFileName = ".verikey-write-probe";

    private readonly StorageProvider _provider;

    /// <summary>创建文件存储。</summary>
    /// <param name="provider">AwAUI 文件选择器。</param>
    public WindowsSafFileStore(StorageProvider provider)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    public async Task<string?> PickDirectoryAsync(CancellationToken cancellationToken = default)
    {
        FilePickerOptions options = new()
        {
            Title = "选择备份目录",
        };

        PickerResult<StorageFolder> result = await _provider.PickFolderAsync(options, cancellationToken).ConfigureAwait(false);
        if (result.Status != PickerStatus.Ok)
        {
            return null;
        }

        return result.Value?.Path;
    }

    /// <inheritdoc />
    public Task<string?> TestWriteAsync(string treeUri, CancellationToken cancellationToken = default)
    {
        try
        {
            string probe = Path.Combine(treeUri, ProbeFileName);
            File.WriteAllBytes(probe, [1]);
            File.Delete(probe);
            return Task.FromResult<string?>(null);
        }
        catch (Exception ex)
        {
            return Task.FromResult<string?>("目录不可写：" + ex.Message);
        }
    }

    /// <inheritdoc />
    public Task<string> WriteAsync(string treeUri, string fileName, byte[] data, CancellationToken cancellationToken = default)
    {
        string path = Path.Combine(treeUri, fileName);
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllBytes(path, data);
        return Task.FromResult(Hash(data));
    }

    /// <inheritdoc />
    public Task<byte[]?> ReadAsync(string treeUri, string fileName, CancellationToken cancellationToken = default)
    {
        string path = Path.Combine(treeUri, fileName);
        return Task.FromResult(File.Exists(path) ? File.ReadAllBytes(path) : null);
    }

    /// <summary>计算文件哈希，与本地文件同步客户端保持同一口径。</summary>
    private static string Hash(byte[] data) => Hex.ToHex(SHA256.HashData(data)).ToLowerInvariant();
}
