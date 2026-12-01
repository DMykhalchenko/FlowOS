// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Net.Codecrete.QrCodeGenerator;

namespace FlowOS.Web.Presentation;

// DEC-340 item 3 — the QR as a file: an SVG for the screen and print, a PNG to download. Both are black on white,
// correction level M and the four-module quiet zone, the same code QrCodeSvg draws inline.
public static class QrCodeImages
{
    public const int PngModulePixels = 10;

    private const int Black = 0x000000;
    private const int White = 0xFFFFFF;

    public static string Svg(string text)
    {
        var qr = QrCodeSvg.Encode(text);
        var side = qr.ViewBoxSize.ToString(CultureInfo.InvariantCulture);
        return $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {side} {side}" width="{side}" height="{side}" shape-rendering="crispEdges"><rect width="{side}" height="{side}" fill="#fff"/><path d="{qr.PathData}" fill="#000"/></svg>""";
    }

    public static byte[] Png(string text) =>
        QrCode.EncodeText(text, QrCode.Ecc.Medium)
            .ToPngBitmap(QrCodeSvg.QuietZoneModules, PngModulePixels, Black, White);
}
