using System.Text;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace Verikey.Core.Totp;

/// <summary>把文本内容渲染成二维码 SVG。</summary>
public static class QrCodeRenderer
{
    /// <summary>静区宽度（模块数），规范要求至少 4。</summary>
    public const int QuietZone = 4;

    /// <summary>
    /// 生成二维码 SVG。返回的 SVG 只带 viewBox，由界面决定实际显示尺寸。
    /// </summary>
    /// <param name="content">二维码承载的内容，通常是 otpauth:// 链接。</param>
    public static string ToSvg(string content)
    {
        bool[,] modules = EncodeModules(content);
        int size = modules.GetLength(0);

        StringBuilder path = new();
        for (int y = 0; y < size; y++)
        {
            int x = 0;
            while (x < size)
            {
                if (!modules[x, y])
                {
                    x++;
                    continue;
                }

                int start = x;
                while (x < size && modules[x, y])
                {
                    x++;
                }

                int length = x - start;
                path.Append('M')
                    .Append(start)
                    .Append(' ')
                    .Append(y)
                    .Append('h')
                    .Append(length)
                    .Append("v1h-")
                    .Append(length)
                    .Append('z');
            }
        }

        StringBuilder svg = new();
        svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 ")
            .Append(size)
            .Append(' ')
            .Append(size)
            .Append("\"><rect width=\"")
            .Append(size)
            .Append("\" height=\"")
            .Append(size)
            .Append("\" fill=\"#ffffff\"/><path d=\"")
            .Append(path)
            .Append("\" fill=\"#000000\"/></svg>");

        return svg.ToString();
    }

    /// <summary>
    /// 编码为模块矩阵，第一维是列、第二维是行，已包含静区。
    /// </summary>
    public static bool[,] EncodeModules(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (content.Length == 0)
        {
            throw new ArgumentException("二维码内容不能为空", nameof(content));
        }

        BitMatrix matrix = Encode(content);
        int size = matrix.Width + QuietZone * 2;
        bool[,] modules = new bool[size, size];

        for (int y = 0; y < matrix.Height; y++)
        {
            for (int x = 0; x < matrix.Width; x++)
            {
                modules[x + QuietZone, y + QuietZone] = matrix[x, y];
            }
        }

        return modules;
    }

    /// <summary>按 1 像素 1 模块编码，得到原始模块矩阵。</summary>
    private static BitMatrix Encode(string content)
    {
        QRCodeWriter writer = new();
        Dictionary<EncodeHintType, object> hints = new()
        {
            [EncodeHintType.MARGIN] = 0,
        };

        return writer.encode(content, BarcodeFormat.QR_CODE, 1, 1, hints);
    }
}
