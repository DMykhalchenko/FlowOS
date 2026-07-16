using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// Guard for #2834: the CreateMenu trigger row («Додати подію») must keep its bottom hairline — the divider
// that separates the create affordance from the feed below. The trigger is an AssistRow, and inside
// FlowMasterDetail it is the SOLE child of .fmd-master, so AssistRow's own `.asr:last-child { border-bottom:
// none }` suppresses it (the divider vanished when CreateMenu moved onto FlowMasterDetail, #2467). The fix
// restores it via `.cm ::deep .fmd-master .asr`; this guard fails if that restore is removed. bUnit has no
// layout engine, so this asserts the committed CSS.
public sealed class CreateMenuCssGuardTests
{
    [Fact]
    public void CreateMenu_RestoresTheTriggerDivider_ScopedToMasterViaDeep()
    {
        var css = ReadCss();

        var rule = Regex.Match(
            css,
            @"\.cm\s*::deep\s*\.fmd-master\s*\.asr\s*\{(?<body>[^}]*)\}",
            RegexOptions.Singleline);
        Assert.True(rule.Success,
            "CreateMenu.razor.css must restore the trigger row's divider with a `.cm ::deep .fmd-master .asr` "
            + "rule — the trigger is .fmd-master's only child, so AssistRow's `.asr:last-child` otherwise "
            + "suppresses its bottom border (#2834).");

        Assert.Contains("border-bottom", rule.Groups["body"].Value);
        // Scoped to .fmd-master so the OPTION rows (.cm-options) keep their own last-child rule.
        Assert.Contains(".fmd-master", css);
    }

    private static string ReadCss()
    {
        var path = Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "CreateMenu.razor.css");
        Assert.True(File.Exists(path), $"CreateMenu.razor.css not found at {path}");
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
