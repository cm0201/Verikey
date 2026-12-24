using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using ZXing;
using ZXing.Common;
using Camera = global::Android.Hardware.Camera;

// 说明：ZXing.Net.Mobile 在 AndroidX 体系下已不可用（它仍依赖被移除的 Android.Support.V4），
// 因此本文件改用 Android 旧版相机 API 自行取帧、再交给 ZXing.Net 核心解码器识别。
// 旧版相机 API 在 Android 平台侧已被标记为过时，但目前是唯一可编译可用的取帧方案，
// 故在此屏蔽相关的过时告警。
#pragma warning disable CS0618

namespace Verikey.Android.Services;

/// <summary>
/// 扫码界面：相机预览 + ZXing 解码。
/// 之所以不用 ZXing.Net.Mobile，是因为该包在 AndroidX 下已经不可用（仍依赖已废弃的 Support.V4），
/// 这里改为直接使用 ZXing.Net 核心解码器配合 Android 相机 API。
/// </summary>
[Activity(
    Label = "扫描二维码",
    Theme = "@android:style/Theme.Black.NoTitleBar.Fullscreen",
    ScreenOrientation = ScreenOrientation.Portrait,
    ConfigurationChanges = ConfigChanges.Orientation
        | ConfigChanges.ScreenSize
        | ConfigChanges.KeyboardHidden
        | ConfigChanges.SmallestScreenSize
        | ConfigChanges.ScreenLayout
        | ConfigChanges.UiMode)]
public sealed class QrScanActivity : Activity
{
    /// <summary>回执 ID 的 Intent 参数名。</summary>
    public const string ExtraRelayId = "relay_id";

    /// <summary>相机权限被拒时回传的特殊内容。</summary>
    public const string OutcomePermissionDenied = "__permission_denied__";

    private const int RequestCameraPermission = 0x0CA3;
    private const int PreferredPreviewWidth = 640;
    private const int PreferredPreviewHeight = 480;

    private readonly MultiFormatReader _reader = new();

    private string _relayId = string.Empty;
    private Camera? _camera;
    private int _frameWidth;
    private int _frameHeight;
    private int _decoding;
    private bool _finished;
    private bool _frontCamera;
    private bool _torchOn;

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

        _reader.Hints = new Dictionary<DecodeHintType, object>
        {
            [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { BarcodeFormat.QR_CODE },
            [DecodeHintType.TRY_HARDER] = true,
        };

        if (CheckSelfPermission(global::Android.Manifest.Permission.Camera) != Permission.Granted)
        {
            RequestPermissions(new[] { global::Android.Manifest.Permission.Camera }, RequestCameraPermission);
            return;
        }

        StartPreview();
    }

    /// <inheritdoc />
    public override void OnRequestPermissionsResult(
        int requestCode,
        string[] permissions,
        Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);

        if (requestCode != RequestCameraPermission)
        {
            return;
        }

        if (grantResults.Length > 0 && grantResults[0] == Permission.Granted)
        {
            StartPreview();
            return;
        }

        // 用户拒绝了相机权限，调用方需要引导用户到系统设置里开启
        Complete(OutcomePermissionDenied);
    }

    /// <inheritdoc />
    // 说明：Activity.OnBackPressed 在 Android 13 起被标记为过时，
    // 但本 Activity 直接继承自 Activity 而非 ComponentActivity，无法使用返回键分发器。
#pragma warning disable CA1422
    public override void OnBackPressed()
    {
        Complete(null);
        base.OnBackPressed();
    }

#pragma warning restore CA1422

    /// <inheritdoc />
    protected override void OnDestroy()
    {
        StopCamera();
        Complete(null);
        base.OnDestroy();
    }

    private void StartPreview()
    {
        int cameraId = ResolveCameraId(_frontCamera);
        if (cameraId < 0)
        {
            Complete(null);
            return;
        }

        Camera? camera;
        try
        {
            camera = Camera.Open(cameraId);
        }
        catch (Exception)
        {
            Complete(null);
            return;
        }

        if (camera is null)
        {
            Complete(null);
            return;
        }

        _camera = camera;
        _torchOn = false;

        try
        {
            Camera.Parameters? parameters = camera.GetParameters();
            if (parameters is not null)
            {
                parameters.PreviewFormat = ImageFormatType.Nv21;

                IList<Camera.Size>? supported = parameters.SupportedPreviewSizes;
                Camera.Size? size = supported is null ? null : ChoosePreviewSize(supported);
                if (size is not null)
                {
                    parameters.SetPreviewSize(size.Width, size.Height);
                    _frameWidth = size.Width;
                    _frameHeight = size.Height;
                }

                camera.SetParameters(parameters);
            }
        }
        catch (Exception)
        {
            // 保留相机默认参数即可
        }

        SurfaceView preview = new(this);
        preview.Holder!.AddCallback(new SurfaceCallback(this));

        FrameLayout root = new(this);
        root.AddView(
            preview,
            new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.MatchParent));

        Button cancel = CreateOverlayButton("取消");
        FrameLayout.LayoutParams cancelLayout = new(
            ViewGroup.LayoutParams.WrapContent,
            ViewGroup.LayoutParams.WrapContent,
            GravityFlags.Bottom | GravityFlags.CenterHorizontal)
        {
            BottomMargin = 96,
        };
        root.AddView(cancel, cancelLayout);
        cancel.Click += (_, _) => Complete(null);

        // 前置摄像头没有闪光灯，只在支持时才显示手电筒按钮。
        if (SupportsTorch())
        {
            Button torch = CreateOverlayButton("手电筒");
            FrameLayout.LayoutParams torchLayout = new(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent,
                GravityFlags.Bottom | GravityFlags.Start)
            {
                BottomMargin = 96,
                LeftMargin = 32,
            };
            root.AddView(torch, torchLayout);
            torch.Click += (_, _) => ToggleTorch(torch);
        }

        if (HasMultipleCameras())
        {
            Button switchButton = CreateOverlayButton("切换摄像头");
            FrameLayout.LayoutParams switchLayout = new(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent,
                GravityFlags.Bottom | GravityFlags.End)
            {
                BottomMargin = 96,
                RightMargin = 32,
            };
            root.AddView(switchButton, switchLayout);
            switchButton.Click += (_, _) => SwitchCamera();
        }

        SetContentView(root);

        camera.SetPreviewCallback(new FrameCallback(this));
    }

    /// <summary>创建覆盖在预览之上的半透明按钮。</summary>
    private Button CreateOverlayButton(string text)
    {
        Button button = new(this)
        {
            Text = text,
        };
        button.SetTextColor(global::Android.Graphics.Color.White);
        button.SetBackgroundColor(global::Android.Graphics.Color.Argb(128, 0, 0, 0));
        return button;
    }

    /// <summary>按朝向查找可用的相机编号；找不到时返回 -1。</summary>
    private static int ResolveCameraId(bool front)
    {
        int count;
        try
        {
            count = Camera.NumberOfCameras;
        }
        catch (Exception)
        {
            return -1;
        }

        for (int i = 0; i < count; i++)
        {
            try
            {
                Camera.CameraInfo info = new();
                Camera.GetCameraInfo(i, info);
                bool match = front
                    ? info.Facing == global::Android.Hardware.CameraFacing.Front
                    : info.Facing == global::Android.Hardware.CameraFacing.Back;
                if (match)
                {
                    return i;
                }
            }
            catch (Exception)
            {
                // 跳过读取失败的相机
            }
        }

        return -1;
    }

    /// <summary>是否同时存在前后摄像头。</summary>
    private static bool HasMultipleCameras()
    {
        try
        {
            return Camera.NumberOfCameras > 1;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>当前相机是否支持闪光灯。</summary>
    private bool SupportsTorch()
    {
        if (_camera is null)
        {
            return false;
        }

        try
        {
            IList<string>? modes = _camera.GetParameters()?.SupportedFlashModes;
            return modes is not null && modes.Contains(Camera.Parameters.FlashModeTorch);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>开关手电筒。</summary>
    private void ToggleTorch(Button button)
    {
        if (_camera is null)
        {
            return;
        }

        try
        {
            Camera.Parameters? parameters = _camera.GetParameters();
            if (parameters is null)
            {
                return;
            }

            _torchOn = !_torchOn;
            parameters.FlashMode = _torchOn ? Camera.Parameters.FlashModeTorch : Camera.Parameters.FlashModeOff;
            _camera.SetParameters(parameters);
            button.Text = _torchOn ? "关闭手电筒" : "手电筒";
        }
        catch (Exception)
        {
            _torchOn = false;
        }
    }

    /// <summary>切换前后摄像头。</summary>
    private void SwitchCamera()
    {
        bool next = !_frontCamera;
        if (ResolveCameraId(next) < 0)
        {
            return;
        }

        _frontCamera = next;
        StopCamera();
        StartPreview();
    }

    private static Camera.Size? ChoosePreviewSize(IList<Camera.Size> sizes)
    {
        Camera.Size? best = null;
        long bestDistance = long.MaxValue;

        foreach (Camera.Size size in sizes)
        {
            if (size.Width <= 0 || size.Height <= 0)
            {
                continue;
            }

            long distance = Math.Abs((long)size.Width - PreferredPreviewWidth)
                + Math.Abs((long)size.Height - PreferredPreviewHeight);

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = size;
            }
        }

        return best;
    }

    private void StartCamera(ISurfaceHolder? holder)
    {
        if (_camera is null || holder is null)
        {
            return;
        }

        try
        {
            _camera.SetPreviewDisplay(holder);
            _camera.StartPreview();
        }
        catch (Exception)
        {
            Complete(null);
        }
    }

    private void StopCamera()
    {
        try
        {
            if (_camera is not null)
            {
                _camera.SetPreviewCallback(null);
                _camera.StopPreview();
                _camera.Release();
                _camera = null;
            }
        }
        catch (Exception)
        {
            // 忽略释放相机时的异常
        }
    }

    private void HandleFrame(byte[]? data)
    {
        if (_finished || data is null || data.Length == 0)
        {
            return;
        }

        // 同一时刻只解码一帧，避免积压
        if (Interlocked.Exchange(ref _decoding, 1) == 1)
        {
            return;
        }

        byte[] frame = (byte[])data.Clone();
        int width = _frameWidth;
        _ = Task.Run(() => Decode(frame, width));
    }

    private void Decode(byte[] frame, int width)
    {
        try
        {
            if (width <= 0)
            {
                return;
            }

            // 相机回调给出的是 NV21 数据，亮度平面在最前面，按长度推算高度
            int height = (frame.Length * 2) / 3 / width;
            if (height <= 0)
            {
                return;
            }

            PlanarYUVLuminanceSource source = new(
                frame,
                width,
                height,
                0,
                0,
                width,
                height,
                reverseHoriz: false);

            BinaryBitmap bitmap = new(new HybridBinarizer(source));
            ZXing.Result? result = _reader.decode(bitmap);

            if (result is not null && !string.IsNullOrEmpty(result.Text))
            {
                Complete(result.Text);
            }
        }
        catch (ReaderException)
        {
            // 本帧没有识别到二维码，等待下一帧
        }
        catch (Exception)
        {
            // 单帧解码异常不影响后续帧
        }
        finally
        {
            Interlocked.Exchange(ref _decoding, 0);
        }
    }

    private void Complete(string? text)
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        ActivityResultRelay.Complete(_relayId, text);
        RunOnUiThread(Finish);
    }

    private sealed class SurfaceCallback : Java.Lang.Object, ISurfaceHolderCallback
    {
        private readonly QrScanActivity _activity;

        public SurfaceCallback(QrScanActivity activity)
        {
            _activity = activity;
        }

        public void SurfaceCreated(ISurfaceHolder? holder)
        {
            _activity.StartCamera(holder);
        }

        public void SurfaceChanged(ISurfaceHolder? holder, Format format, int width, int height)
        {
        }

        public void SurfaceDestroyed(ISurfaceHolder? holder)
        {
        }
    }

    private sealed class FrameCallback : Java.Lang.Object, Camera.IPreviewCallback
    {
        private readonly QrScanActivity _activity;

        public FrameCallback(QrScanActivity activity)
        {
            _activity = activity;
        }

        public void OnPreviewFrame(byte[]? data, Camera? camera)
        {
            _activity.HandleFrame(data);
        }
    }
}
