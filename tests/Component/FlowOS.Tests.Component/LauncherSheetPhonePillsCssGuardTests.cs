// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #11746 / D52-N19 — on a phone an odd last tile of «Навчання» takes the whole row. bUnit has no layout engine, so this asserts the committed CSS.
public sealed class LauncherSheetPhonePillsCssGuardTests
{
    private const string Opening = "/* D52-N19";

    [Fact]
    public void OnAPhone_AnOddLastTile_TakesTheWholeRow()
    {
        var phone = PhoneBlock();

        Assert.Matches(@"\.dp-tiles > \.dp-tile:last-child:nth-child\(odd of \.dp-tile:not\(\.dp-tile--wide\):not\(\.dp-tile--lead\)\)\s*\{[^}]*grid-column:\s*span 2", phone);
    }

    // The block this guard owns: from its opening comment to the brace that closes its media query (a closing brace in column 0).
    private static string PhoneBlock()
    {
        var css = ReadCss();
        var opening = css.IndexOf(Opening, StringComparison.Ordinal);
        Assert.True(opening >= 0, "no D52-N19 block in LauncherSheet.razor.css.");
        var rest = css[opening..];
        var media = Regex.Match(rest, @"@media \(max-width: 767\.98px\) \{(?<body>.*?)\n\}", RegexOptions.Singleline);
        Assert.True(media.Success, "the D52-N19 rules are not inside a phone media query.");
        return media.Groups["body"].Value;
    }

    private static string ReadCss()
    {
        var current = AppContext.BaseDirectory;
        while (current is not null && !File.Exists(Path.Combine(current, "FlowOS.sln")))
            current = Path.GetDirectoryName(current);

        return File.ReadAllText(Path.Combine(current!, "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "LauncherSheet.razor.css")).ReplaceLineEndings("\n");
    }
}
