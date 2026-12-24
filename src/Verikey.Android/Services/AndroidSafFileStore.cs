using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using AndroidX.DocumentFile.Provider;
using Verikey.Core.Crypto;
using Verikey.Core.Data.Backup;

namespace Verikey.Android.Services;

/// <summary>
/// 基于 SAF（存储访问框架）的本地目录访问实现。
/// 目录通过系统目录选择器选取，文件读写都通过 <see cref="DocumentFile"/> 完成。
/// </summary>
public sealed class AndroidSafFileStore : ISafFileStore
{
    private const string JsonMimeType = "application/json";
    private const string ProbeMimeType = "application/octet-stream";
    private const string ProbeFileName = ".verikey-write-probe";

    private readonly Func<Activity> _activityProvider;

    /// <summary>创建 SAF 文件存储。</summary>
    /// <param name="activity">宿主 Activity。</param>
    public AndroidSafFileStore(Activity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        _activityProvider = () => activity;
    }

    /// <summary>创建 SAF 文件存储。</summary>
    /// <param name="activityProvider">获取当前 Activity 的委托。</param>
    public AndroidSafFileStore(Func<Activity> activityProvider)
    {
        ArgumentNullException.ThrowIfNull(activityProvider);
        _activityProvider = activityProvider;
    }

    /// <inheritdoc />
    public Task<string?> PickDirectoryAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Activity? activity = _activityProvider();
        if (activity is null)
        {
            return Task.FromResult<string?>(null);
        }

        TaskCompletionSource<string?> source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string relayId = ActivityResultRelay.Register(source);

        Intent intent = new(activity, typeof(SafPickerActivity));
        intent.PutExtra(SafPickerActivity.ExtraRelayId, relayId);
        activity.StartActivity(intent);

        return source.Task.WaitAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<string?> TestWriteAsync(string treeUri, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(treeUri);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            DocumentFile? tree = OpenTree(treeUri);
            if (tree is null)
            {
                return Task.FromResult<string?>("无法访问所选目录");
            }

            if (!tree.CanWrite())
            {
                return Task.FromResult<string?>("所选目录不可写");
            }

            DocumentFile? probe = tree.CreateFile(ProbeMimeType, ProbeFileName);
            if (probe is null)
            {
                return Task.FromResult<string?>("无法在所选目录创建文件");
            }

            probe.Delete();
            return Task.FromResult<string?>(null);
        }
        catch (Exception ex)
        {
            return Task.FromResult<string?>(ex.Message);
        }
    }

    /// <inheritdoc />
    public Task<string> WriteAsync(
        string treeUri,
        string fileName,
        byte[] data,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(treeUri);
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(data);
        cancellationToken.ThrowIfCancellationRequested();

        DocumentFile? tree = OpenTree(treeUri)
            ?? throw new IOException("无法访问所选目录");

        DocumentFile? file = tree.FindFile(fileName);
        if (file is null)
        {
            file = tree.CreateFile(JsonMimeType, fileName)
                ?? throw new IOException("无法在所选目录创建文件");
        }

        global::Android.Net.Uri? fileUri = file.Uri;
        if (fileUri is null)
        {
            throw new IOException("无法获取备份文件地址");
        }

        using (Stream? stream = ResolveContext().ContentResolver!.OpenOutputStream(fileUri, "wt"))
        {
            if (stream is null)
            {
                throw new IOException("无法写入备份文件");
            }

            stream.Write(data, 0, data.Length);
            stream.Flush();
        }

        return Task.FromResult(Hex.ToHex(SHA256.HashData(data)).ToLowerInvariant());
    }

    /// <inheritdoc />
    public Task<byte[]?> ReadAsync(
        string treeUri,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(treeUri);
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        cancellationToken.ThrowIfCancellationRequested();

        DocumentFile? tree = OpenTree(treeUri);
        if (tree is null)
        {
            return Task.FromResult<byte[]?>(null);
        }

        DocumentFile? file = tree.FindFile(fileName);
        if (file is null || !file.Exists())
        {
            return Task.FromResult<byte[]?>(null);
        }

        global::Android.Net.Uri? fileUri = file.Uri;
        if (fileUri is null)
        {
            return Task.FromResult<byte[]?>(null);
        }

        using Stream? stream = ResolveContext().ContentResolver!.OpenInputStream(fileUri);
        if (stream is null)
        {
            return Task.FromResult<byte[]?>(null);
        }

        using MemoryStream buffer = new();
        stream.CopyTo(buffer);
        return Task.FromResult<byte[]?>(buffer.ToArray());
    }

    private DocumentFile? OpenTree(string treeUri)
    {
        global::Android.Net.Uri? uri = global::Android.Net.Uri.Parse(treeUri);
        if (uri is null)
        {
            return null;
        }

        return DocumentFile.FromTreeUri(ResolveContext(), uri);
    }

    private Context ResolveContext()
    {
        Activity? activity = _activityProvider();
        return activity?.ApplicationContext ?? Application.Context;
    }
}
