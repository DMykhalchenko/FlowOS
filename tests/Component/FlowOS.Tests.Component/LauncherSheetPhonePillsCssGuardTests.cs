// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #11746 / D52-N19 (boards MenuPlacesTeach360, MenuPlacesStudentOdd360) — on a phone the pills of a place stand in two equal columns, so the three places lay
// their keys out the same way at every width; an odd last pill, and an odd last tile, take the whole row. bUnit has no layout engine, so this asserts the
// committed CSS: the rules, the phone range they hold in, and that they come after the base rules they override.
public sealed class LauncherSheetPhonePillsCssGuardTests
{
    private const string Opening = "/* D52-N19";

    [Fact]
    public void OnAPhone_ThePillsStandInTwoEqualColumns_AndALongLabelWraps()
    {
        var phone = PhoneBlock();

        Assert.Matches(@"\.dp-pills\s*\{[^}]*display:\s*grid;[^}]*grid-template-columns:\s*repeat\(2,\s*minmax\(0,\s*1fr\)\)", phone);
        Assert.Matches(@"\.dp-pill\s*\{[^}]*height:\s*auto;[^}]*min-height:\s*44px;[^}]*text-align:\s*left", phone);
    }

    [Fact]
    public void OnAPhone_AnOddLastPillAndAnOddLastTile_TakeTheWholeRow()
    {
        var phone = PhoneBlock();

        Assert.Matches(@"\.dp-pill:last-child:nth-child\(odd\)\s*\{[^}]*grid-column:\s*span 2;[^}]*justify-content:\s*center", phone);
        Assert.Matches(@"\.dp-tiles > \.dp-tile:last-child:nth-child\(odd of \.dp-tile:not\(\.dp-tile--wide\):not\(\.dp-tile--lead\)\)\s*\{[^}]*grid-column:\s*span 2", phone);
    }

    // D52-X29b (#11658): «Налаштування» of a place is a desk-only pill — on a phone the place's settings are a row in «Усе про …», so the pill is not drawn,
    // and the pill before it, when odd, is the last one standing and takes the whole row.
    [Fact]
    public void OnAPhone_TheDeskOnlyPillIsNotDrawn_AndTheOddPillBeforeItTakesTheWholeRow()
    {
        var phone = PhoneBlock();

        Assert.Matches(@"\.dp-pill--desk\s*\{[^}]*display:\s*none", phone);
        Assert.Matches(@"\.dp-pill:has\(\+ \.dp-pill--desk:last-child\):nth-child\(odd\)\s*\{[^}]*grid-column:\s*span 2;[^}]*justify-content:\s*center", phone);
    }

    [Fact]
    public void ThePhoneRules_ComeAfterTheBaseRulesTheyOverride()
    {
        var css = ReadCss();
        var opening = css.IndexOf(Opening, StringComparison.Ordinal);

        Assert.True(opening > Regex.Match(css, @"(?m)^\.dp-pill \{").Index, "the phone block must follow the base .dp-pill rule, or the base rule wins.");
        Assert.True(opening > Regex.Match(css, @"(?m)^\.dp-pills \{").Index, "the phone block must follow the base .dp-pills rule, or the base rule wins.");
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
