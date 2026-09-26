// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.RegularExpressions;
using FlowOS.Web.Presentation;
using Net.Codecrete.QrCodeGenerator;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed partial class QrCodeSvgTests
{
    private const string PageUrl = "https://pay.mbnk.biz/2609267xKzq1QpN8";

    // #6360 — the path must draw EXACTLY the encoder's dark modules, offset by the quiet zone: every dark
    // module covered, no light one. Rebuilding the module set from the path and comparing it cell by cell
    // is what makes "the QR encodes the PageUrl" a claim about the drawing, not about the encoder's input.
    [Fact]
    public void ThePath_DrawsExactlyTheEncodersDarkModules_InsideTheQuietZone()
    {
        var reference = QrCode.EncodeText(PageUrl, QrCode.Ecc.Medium);
        var svg = QrCodeSvg.Encode(PageUrl);

        Assert.Equal(reference.Size + (2 * QrCodeSvg.QuietZoneModules), svg.ViewBoxSize);

        var drawn = DrawnModules(svg.PathData);
        for (var y = 0; y < reference.Size; y++)
        {
            for (var x = 0; x < reference.Size; x++)
            {
                var cell = (x + QrCodeSvg.QuietZoneModules, y + QrCodeSvg.QuietZoneModules);
                Assert.True(reference.GetModule(x, y) == drawn.Remove(cell), $"module ({x},{y})");
            }
        }

        Assert.Empty(drawn);
    }

    // The control: an instrument that answered the same for every input could not say no about any.
    [Fact]
    public void ADifferentAddress_DrawsADifferentCode()
    {
        Assert.NotEqual(QrCodeSvg.Encode(PageUrl).PathData, QrCodeSvg.Encode(PageUrl + "x").PathData);
    }

    private static HashSet<(int X, int Y)> DrawnModules(string pathData)
    {
        var cells = new HashSet<(int X, int Y)>();
        foreach (Match run in RunPattern().Matches(pathData))
        {
            var x = int.Parse(run.Groups["x"].Value, CultureInfo.InvariantCulture);
            var y = int.Parse(run.Groups["y"].Value, CultureInfo.InvariantCulture);
            var width = int.Parse(run.Groups["w"].Value, CultureInfo.InvariantCulture);
            for (var dx = 0; dx < width; dx++)
            {
                Assert.True(cells.Add((x + dx, y)), $"cell ({x + dx},{y}) drawn twice");
            }
        }

        Assert.Equal(pathData.Length, RunPattern().Matches(pathData).Sum(m => m.Length));
        return cells;
    }

    [GeneratedRegex(@"M(?<x>\d+),(?<y>\d+)h(?<w>\d+)v1h-\k<w>z")]
    private static partial Regex RunPattern();
}
