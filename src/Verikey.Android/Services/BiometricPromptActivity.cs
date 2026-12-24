using System;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Biometric;
using AndroidX.Fragment.App;
using Java.Lang;
using Java.Util.Concurrent;
using Javax.Crypto;
using Verikey.Core.Platform;

namespace Verikey.Android.Services;

/// <summary>
/// 承载系统生物识别提示的透明 Activity。
/// 宿主 Activity 不是 FragmentActivity，无法直接承载 AndroidX 的 BiometricPrompt，
/// 因此单独用一个透明 Activity 弹出提示，再通过回执把结果送回调用方。
///
/// 密钥要求每次使用都通过用户认证（auth-per-use），系统只在认证回调里放行同一个
/// <see cref="Cipher"/>，因此加解密都必须在这里完成：认证成功后直接用
/// <c>AuthenticationResult.CryptoObject.Cipher</c> 执行 doFinal。
/// </summary>
[Activity(
    Label = "Verikey 生物识别",
    Theme = "@android:style/Theme.Translucent.NoTitleBar",
    ExcludeFromRecents = true,
    NoHistory = true,
    ConfigurationChanges = ConfigChanges.Orientation
        | ConfigChanges.ScreenSize
        | ConfigChanges.KeyboardHidden
        | ConfigChanges.SmallestScreenSize
        | ConfigChanges.ScreenLayout
        | ConfigChanges.UiMode)]
public sealed class BiometricPromptActivity : FragmentActivity
{
    /// <summary>回执 ID 的 Intent 参数名。</summary>
    public const string ExtraRelayId = "relay_id";

    /// <summary>操作模式的 Intent 参数名。</summary>
    public const string ExtraMode = "mode";

    /// <summary>加密模式下 DEK 的 Intent 参数名（Base64）。</summary>
    public const string ExtraDek = "dek";

    /// <summary>加密模式。</summary>
    internal const string ModeEncrypt = "encrypt";

    /// <summary>解密模式。</summary>
    internal const string ModeDecrypt = "decrypt";

    /// <summary>验证成功的回执内容。</summary>
    internal const string OutcomeSuccess = "success";

    /// <summary>验证失败的前缀，后接平台错误码。</summary>
    internal const string OutcomeErrorPrefix = "error:";

    /// <summary>携带二进制结果的前缀，后接 Base64 数据。</summary>
    internal const string OutcomeDataPrefix = "data:";

    private string _relayId = string.Empty;
    private string _mode = ModeDecrypt;
    private string _dekBase64 = string.Empty;

    /// <summary>弹出生物识别提示并等待结果。</summary>
    /// <param name="activityProvider">获取宿主 Activity 的委托。</param>
    /// <param name="mode">操作模式。</param>
    /// <param name="dekBase64">加密模式下的 DEK（Base64）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>回执内容：成功为 <see cref="OutcomeSuccess"/>，失败为错误前缀加平台错误码。</returns>
    internal static async Task<string> RequestAsync(
        Func<Activity> activityProvider,
        string mode,
        string dekBase64,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(activityProvider);

        Activity? activity = activityProvider();
        if (activity is null)
        {
            throw new BiometricException(BiometricError.MissingPlugin, "当前没有可用的宿主 Activity");
        }

        TaskCompletionSource<string?> source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string relayId = ActivityResultRelay.Register(source);

        Intent intent = new(activity, typeof(BiometricPromptActivity));
        intent.PutExtra(ExtraRelayId, relayId);
        intent.PutExtra(ExtraMode, mode);
        if (!string.IsNullOrEmpty(dekBase64))
        {
            intent.PutExtra(ExtraDek, dekBase64);
        }

        activity.StartActivity(intent);

        string? outcome = await source.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        return outcome ?? OutcomeErrorPrefix + "unknown";
    }

    /// <summary>把回执中的二进制结果解出来。</summary>
    internal static byte[] DecodeData(string outcome)
    {
        if (!outcome.StartsWith(OutcomeDataPrefix, StringComparison.Ordinal))
        {
            throw new BiometricException(BiometricError.BadResponse, "生物识别未返回可用数据");
        }

        try
        {
            return Convert.FromBase64String(outcome[OutcomeDataPrefix.Length..]);
        }
        catch (FormatException)
        {
            throw new BiometricException(BiometricError.BadResponse, "生物识别数据格式错误");
        }
    }

    /// <inheritdoc />
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        _relayId = Intent?.GetStringExtra(ExtraRelayId) ?? string.Empty;
        if (string.IsNullOrEmpty(_relayId))
        {
            Finish();
            return;
        }

        _mode = Intent?.GetStringExtra(ExtraMode) ?? ModeDecrypt;
        _dekBase64 = Intent?.GetStringExtra(ExtraDek) ?? string.Empty;

        Cipher cipher;
        try
        {
            cipher = _mode == ModeEncrypt
                ? BiometricKeyStore.CreateEncryptCipher()
                : BiometricKeyStore.CreateDecryptCipher(BiometricKeyStore.LoadBlob() ?? throw new InvalidOperationException("生物识别密文不存在"));
        }
        catch (System.Exception)
        {
            ActivityResultRelay.Complete(_relayId, OutcomeErrorPrefix + "unknown");
            Finish();
            return;
        }

        BiometricPrompt prompt = new(this, new MainThreadExecutor(), new PromptCallback(this, _relayId));

        BiometricPrompt.PromptInfo info = new BiometricPrompt.PromptInfo.Builder()
            .SetTitle("解锁 Verikey")
            .SetSubtitle("请验证身份以解锁验证码")
            .SetNegativeButtonText("取消")
            .SetAllowedAuthenticators(BiometricManager.Authenticators.BiometricStrong)
            .Build();

        prompt.Authenticate(info, new BiometricPrompt.CryptoObject(cipher));
    }

    /// <inheritdoc />
    protected override void OnDestroy()
    {
        // 界面被系统回收时也要回执，避免调用方一直等待
        ActivityResultRelay.Complete(_relayId, OutcomeErrorPrefix + "unknown");
        base.OnDestroy();
    }

    private sealed class PromptCallback : BiometricPrompt.AuthenticationCallback
    {
        private readonly BiometricPromptActivity _activity;
        private readonly string _relayId;

        public PromptCallback(BiometricPromptActivity activity, string relayId)
        {
            _activity = activity;
            _relayId = relayId;
        }

        public override void OnAuthenticationError(int errorCode, ICharSequence? errString)
        {
            ActivityResultRelay.Complete(_relayId, OutcomeErrorPrefix + errorCode);
            _activity.Finish();
        }

        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult result)
        {
            Cipher? cipher = result.CryptoObject?.Cipher;
            if (cipher is null)
            {
                ActivityResultRelay.Complete(_relayId, OutcomeErrorPrefix + "unknown");
                _activity.Finish();
                return;
            }

            try
            {
                byte[] payload = _activity._mode == ModeEncrypt ? Encrypt(cipher) : Decrypt(cipher);
                ActivityResultRelay.Complete(_relayId, OutcomeDataPrefix + Convert.ToBase64String(payload));
            }
            catch (System.Exception)
            {
                ActivityResultRelay.Complete(_relayId, OutcomeErrorPrefix + "unknown");
            }

            _activity.Finish();
        }

        /// <summary>加密模式下用认证后的 Cipher 加密 DEK。</summary>
        private byte[] Encrypt(Cipher cipher)
        {
            byte[] dek = Convert.FromBase64String(_activity._dekBase64);
            byte[] cipherText = cipher.DoFinal(dek)!;
            byte[] iv = cipher.GetIV()!;

            byte[] blob = new byte[iv.Length + cipherText.Length];
            System.Buffer.BlockCopy(iv, 0, blob, 0, iv.Length);
            System.Buffer.BlockCopy(cipherText, 0, blob, iv.Length, cipherText.Length);
            return blob;
        }

        /// <summary>解密模式下用认证后的 Cipher 解出 DEK。</summary>
        private byte[] Decrypt(Cipher cipher)
        {
            byte[] blob = BiometricKeyStore.LoadBlob()
                ?? throw new InvalidOperationException("生物识别密文不存在");

            return cipher.DoFinal(BiometricKeyStore.ExtractCipherText(blob))!;
        }
    }

    /// <summary>把任务投递到主线程执行的执行器（Android 11 之前没有 Context.MainExecutor）。</summary>
    private sealed class MainThreadExecutor : Java.Lang.Object, IExecutor
    {
        private readonly Handler _handler = new(Looper.MainLooper!);

        public void Execute(IRunnable? command)
        {
            if (command is null)
            {
                return;
            }

            _handler.Post(new Runnable(command.Run));
        }
    }
}
