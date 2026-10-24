// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D41-S2/S3: hover and press of a feed row are the --state-* plane, which lightens on the dark theme. --key-press is a black plane there (rgba(0,0,0,.22)) and read as a dark slab
// on staging, against DeskActual. A stylesheet guard, because the dark/light direction is a measured pixel claim and a source guard stops the row going back to --key-press.
public sealed class FlowClassRowStateTokensCssGuardTests
{
    [Fact]
    public void ClassRow_HoverAndPress_UseTheStateTokens_NotKeyPress()
    {
        var row = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowClassRow.razor.css");
        var theme = ReadCss("src", "Web", "FlowOS.Web", "wwwroot", "css", "radzen-theme.css");

        Assert.Matches(@"\.cr--clickable:hover\s*\{\s*background:\s*var\(--state-hover\);", row);
        Assert.Matches(@"\.cr--clickable:active\s*\{\s*background:\s*var\(--state-press\);", row);
        Assert.DoesNotContain("--key-press", row);

        // The instrument must be able to answer "no": the dark theme block declares a LIGHTER --state-hover than the light one.
        Assert.Contains("--state-hover: rgba(236,228,212,.07)", theme);
        Assert.Contains("--state-hover: rgba(42,38,32,.06)", theme);
    }

    private static string ReadCss(params string[] path)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        return Regex.Replace(File.ReadAllText(Path.Combine([dir!, .. path])), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
