using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// Guard for #2821: FlowUpload's native <input type=file> must be hidden through `::deep`. `<InputFile>`
// is a child component, so Blazor CSS isolation never stamps FlowUpload's `b-*` scope on the <input> it
// renders — a bare `.fu-input { opacity:0 }` compiles to `.fu-input[b-…]` and matches NOTHING, leaving the
// raw "Choose File" chrome visible next to the canon "+ Add photo" trigger (a recurrence of #2757/#2764).
// bUnit has no layout engine, so this asserts the committed CSS keeps the ::deep form.
public sealed class FlowUploadCssGuardTests
{
    [Fact]
    public void FlowUpload_HidesNativeInput_ViaDeep()
    {
        var css = ReadFlowUploadCss();

        // The hide rule must scope the ANCESTOR (.fu) via ::deep, not the input itself.
        var deepRule = Regex.Match(
            css,
            @"\.fu\s*::deep\s*\.fu-input\s*\{(?<body>[^}]*)\}",
            RegexOptions.Singleline);
        Assert.True(deepRule.Success,
            "FlowUpload.razor.css must hide .fu-input through a `.fu ::deep .fu-input` rule — a bare " +
            "scoped `.fu-input {}` never reaches the InputFile-rendered <input> (#2821/#2757).");

        var body = deepRule.Groups["body"].Value;
        Assert.Contains("opacity: 0", body);
        Assert.Contains("position: absolute", body);
    }

    [Fact]
    public void FlowUpload_HasNoBareUnscopedInputHide()
    {
        // Strip comments first — the explanatory comment above the rule legitimately spells out the broken
        // `.fu-input {…}` form, and the guard must inspect real rules, not prose about them.
        var css = Regex.Replace(ReadFlowUploadCss(), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        // A bare `.fu-input {` at the start of a rule (not preceded by `::deep `) is the broken form that
        // compiled to `.fu-input[b-…]` and matched nothing. Only the ::deep-scoped variant is allowed.
        var bare = Regex.Match(css, @"(?<!::deep\s)(?<![\w.\-])\.fu-input\s*\{", RegexOptions.Singleline);
        Assert.False(bare.Success,
            "A bare `.fu-input {` rule is scoped to FlowUpload and cannot reach the InputFile's <input>. " +
            "Use `.fu ::deep .fu-input` instead (#2821).");
    }

    // #13713 — everything inside the crop stage is absolutely positioned, so in a flex column its auto margins shrink it to 0×0:
    // from 1024 px the frame was gone and the photo lay over the sheet. The width is stated, never left to the content.
    [Fact]
    public void TheCropStage_StatesItsOwnWidth()
    {
        var css = Regex.Replace(ReadFlowUploadCss(), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        var stage = Regex.Match(css, @"^\.fu-crop\s*\{(?<body>[^}]*)\}", RegexOptions.Multiline);

        Assert.Matches(@"(?<![\w-])width:\s*100%", stage.Groups["body"].Value);
    }

    private static string ReadFlowUploadCss()
    {
        var path = Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowUpload.razor.css");
        Assert.True(File.Exists(path), $"FlowUpload.razor.css not found at {path}");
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
