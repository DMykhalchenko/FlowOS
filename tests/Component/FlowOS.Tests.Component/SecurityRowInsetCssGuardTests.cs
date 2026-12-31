// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13959 (boards SecurityFull, SecurityFullShareOff) — the rows of «Безпека» stood 16px inside their section label and their switches.
// CSS-source guards: the edges are measured live at 390 and 1440 px; this stops the inset coming back in the browser or in the app.
public sealed class SecurityRowInsetCssGuardTests
{
    [Fact]
    public void TheRowsOfTheWeb_HaveNoSideInset_AndNeitherDoTheirKeys()
    {
        var css = ReadCss("src", "Web", "FlowOS.Web", "Components", "Shared", "Settings", "SecuritySettingsBody.razor.css");

        Assert.Contains("padding-inline: 0", Rule(css, @"\.sec-list ::deep \.asr--settings\s*\{"));
        Assert.Contains("padding-inline: 0", Rule(css, @"\.sec-list \.sec-act,\s*\.sec-list \.sec-act-none\s*\{"));
    }

    [Fact]
    public void TheRowsOfTheApp_HaveNoSideInset()
    {
        var css = ReadCss("src", "Web", "FlowOS.Web.UI", "Components", "Shared", "Settings", "MySecurityBody.razor.css");

        Assert.Contains("padding-inline: 0", Rule(css, @"\.msec ::deep \.asr--settings\s*\{"));
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, selectorPattern + @"(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found");
        return m.Groups["body"].Value;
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
