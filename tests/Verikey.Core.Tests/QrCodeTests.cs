using Verikey.Core.Totp;
using Xunit;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace Verikey.Core.Tests;

/// <summary>二维码生成测试。</summary>
public class QrCodeTests
{
    private const string SampleUri =
        "otpauth://totp/Example:alice%40example.com?secret=JBSWY3DPEHPK3PXP&issuer=Example&algorithm=SHA1&digits=6&period=30";

    [Fact]
    public void EncodeModules_包含静区()
    {
        bool[,] modules = QrCodeRenderer.EncodeModules(SampleUri);

        int size = modules.GetLength(0);
        Assert.Equal(size, modules.GetLength(1));

        // 静区四周必须全白。
        for (int i = 0; i < size; i++)
        {
            Assert.False(modules[0, i]);
            Assert.False(modules[size - 1, i]);
            Assert.False(modules[i, 0]);
            Assert.False(modules[i, size - 1]);
        }
    }

    [Fact]
    public void EncodeModules_可被解码回原文()
    {
        bool[,] modules = QrCodeRenderer.EncodeModules(SampleUri);

        Assert.Equal(SampleUri, Decode(modules));
    }

    [Fact]
    public void ToSvg_包含视图与路径()
    {
        string svg = QrCodeRenderer.ToSvg(SampleUri);

        Assert.Contains("<svg", svg);
        Assert.Contains("viewBox=\"0 0 ", svg);
        Assert.Contains("<path d=\"M", svg);
        Assert.Contains("</svg>", svg);
    }

    [Fact]
    public void ToSvg_空内容抛异常()
    {
        Assert.Throws<ArgumentException>(() => QrCodeRenderer.ToSvg(string.Empty));
    }

    /// <summary>把模块矩阵还原成位图并解码，验证二维码本身可用。</summary>
    private static string Decode(bool[,] modules)
    {
        // 每个模块放大成 4x4 像素，接近屏幕上的实际尺寸，便于解码器识别定位图案。
        const int Scale = 4;
        int size = modules.GetLength(0);
        int pixels = size * Scale;
        byte[] luminances = new byte[pixels * pixels];
        for (int y = 0; y < pixels; y++)
        {
            for (int x = 0; x < pixels; x++)
            {
                bool dark = modules[x / Scale, y / Scale];
                luminances[(y * pixels) + x] = dark ? (byte)0 : (byte)255;
            }
        }

        LuminanceSource source = new RGBLuminanceSource(
            luminances,
            pixels,
            pixels,
            RGBLuminanceSource.BitmapFormat.Gray8);
        BinaryBitmap bitmap = new BinaryBitmap(new HybridBinarizer(source));

        try
        {
            Result? result = new QRCodeReader().decode(bitmap);
            return result?.Text ?? string.Empty;
        }
        catch (System.Exception ex)
        {
            throw new Xunit.Sdk.XunitException($"解码失败：{ex}");
        }
    }
}
