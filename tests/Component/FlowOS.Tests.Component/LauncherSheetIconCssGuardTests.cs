using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// CSS guards of the «Меню» sheet: bUnit has no layout engine, so these read the committed stylesheet.
public sealed class LauncherSheetIconCssGuardTests
{
    // #8298 (board MeStudent): a <button> does not inherit the page font, so the person card's language key «UA» was drawn in the browser's own sans; the email line is 13/500.
    [Fact]
    public void PersonCard_LanguageKeyUsesTheSansFont_AndTheEmailIs500()
    {
        var css = Regex.Replace(ReadLauncherCss(), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        var ctl = Regex.Match(css, @"\.dp-btn--ctl ::deep button,\s*\.dp-btn--ctl ::deep \.flow-lang-cycle\s*\{(?<body>[^}]*)\}", RegexOptions.Singleline);
        Assert.True(ctl.Success);
        Assert.Contains("font-family: var(--sans)", ctl.Groups["body"].Value);

        var mail = Regex.Match(css, @"\.dp-mail\s*\{(?<body>[^}]*)\}", RegexOptions.Singleline);
        Assert.True(mail.Success);
        Assert.Contains("font-weight: 500", mail.Groups["body"].Value);
    }

    private static string ReadLauncherCss()
    {
        var path = Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "LauncherSheet.razor.css");
        Assert.True(File.Exists(path), $"LauncherSheet.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
