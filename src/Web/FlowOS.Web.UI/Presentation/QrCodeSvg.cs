// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text;
using Net.Codecrete.QrCodeGenerator;

namespace FlowOS.Web.Presentation;

/// <summary>
/// A QR code as the two things an inline <c>&lt;svg&gt;</c> needs: the side of its <c>viewBox</c> (modules
/// plus the quiet zone on both sides) and one path drawing every dark module. Rendered on the server so a
/// page needs no script and no JS interop to show one (#6360).
/// </summary>
public sealed record QrCodeSvg(int ViewBoxSize, string PathData)
{
    // The QR specification's minimum quiet zone. A plate around the SVG does not replace it: some phone
    // cameras measure the light margin from the modules, not from the plate's edge.
    public const int QuietZoneModules = 4;

    // Medium (~15% recovery) — a URL of a hosted checkout page stays at a low version, so the code stays
    // coarse enough to scan off a screen at arm's length, with room for glare on the display.
    public static QrCodeSvg Encode(string text)
    {
        var qr = QrCode.EncodeText(text, QrCode.Ecc.Medium);
        var path = new StringBuilder();
        for (var y = 0; y < qr.Size; y++)
        {
            var x = 0;
            while (x < qr.Size)
            {
                if (!qr.GetModule(x, y))
                {
                    x++;
                    continue;
                }

                var runStart = x;
                while (x < qr.Size && qr.GetModule(x, y))
                {
                    x++;
                }

                path.Append(CultureInfo.InvariantCulture,
                    $"M{runStart + QuietZoneModules},{y + QuietZoneModules}h{x - runStart}v1h{runStart - x}z");
            }
        }

        return new QrCodeSvg(qr.Size + (2 * QuietZoneModules), path.ToString());
    }
}
