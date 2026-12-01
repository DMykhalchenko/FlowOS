// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #11785 — the language/theme cluster rides the header row at the right of the account card and its theme key hangs below the row, so the status line of the code step («Ми надіслали код на …») began
// under it and its first line ran beneath the key (measured at 390 and 1440). bUnit has no layout, so the rule is read as text: the status line keeps a gutter as wide as the key (40 px) and its margin on each side.
public sealed class SignInCodeStatusGutterTests
{
    private const int KeyWidth = 40;

    [Fact]
    public void TheStatusLineOfTheCodeStep_KeepsAGutterWideEnoughForTheThemeKeyOnEachSide()
    {
        var match = Regex.Match(Css(), @"\.auth-hint\[role=""status""\]\s*\{[^{}]*padding-inline:\s*(?<px>\d+)px", RegexOptions.Singleline);

        Assert.True(match.Success, "the status line of the code step has no gutter rule");
        Assert.True(int.Parse(match.Groups["px"].Value) >= KeyWidth + 16, "the gutter is narrower than the theme key and its margin");
    }

    private static string Css()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return File.ReadAllText(Path.Combine(dir!, "src", "Web", "FlowOS.Web", "Components", "Pages", "Account", "SignInPage.razor.css"));
    }
}
