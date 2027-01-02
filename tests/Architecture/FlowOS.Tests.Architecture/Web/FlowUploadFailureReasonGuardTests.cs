// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #10178 (D52-U1): after a photo is picked the person is told WHAT failed, because the next move differs - the page did not answer (check the connection), the photo cannot be opened (choose another),
/// the framed photo could not be prepared (try again). Only an unreadable photo is the photo's fault; anything the script cannot tell apart is «noanswer». A failure path that passes no reason gives the
/// person the wrong line (before this, one sentence blamed the photo for a stalled page), and a gallery-full line that names a number the limit no longer is would mislead.
/// </summary>
public sealed class FlowUploadFailureReasonGuardTests
{
    private static readonly string Root = FindRepoRoot();

    private static string Read(params string[] path) => File.ReadAllText(Path.Combine([Root, .. path]));

    private static readonly string[] Reasons = ["noanswer", "unreadable", "prepare"];

    [Fact]
    public void EveryFailurePathOfTheScript_NamesItsReason()
    {
        var js = Read("src", "Web", "FlowOS.Web", "wwwroot", "js", "photo-crop.js");

        var calls = js.Split('\n').Where(l => l.Contains("failPick(", StringComparison.Ordinal) && !l.Contains("function failPick", StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(calls);
        Assert.All(calls, line => Assert.True(
            Reasons.Any(r => line.Contains($"'{r}'", StringComparison.Ordinal)),
            $"a failPick call names no reason ('noanswer' | 'unreadable' | 'prepare'): {line.Trim()}"));
    }

    [Fact]
    public void EachReason_HasItsOwnLine_AndItsOwnRule()
    {
        var razor = Read("src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowUploadStatus.razor");
        var css = Read("src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowUploadStatus.razor.css");

        foreach (var reason in Reasons)
        {
            Assert.Contains($"data-reason=\"{reason}\"", razor);
            Assert.Matches($@"\[data-pick-reason=""{reason}""\]\s*\.fu-pick-failed\[data-reason=""{reason}""\]", css);
        }
    }

    [Fact]
    public void TheGalleryFullLine_NamesTheLimitTheGalleryHas()
    {
        var limit = Regex.Match(Read("src", "Web", "FlowOS.Web.UI", "Components", "Shared", "PhotoLimits.cs"), @"MaxGalleryPhotos\s*=\s*(\d+)").Groups[1].Value;
        var localizer = Read("src", "BuildingBlocks", "FlowOS.BuildingBlocks.Application", "Errors", "DomainErrorLocalizer.cs");

        var lines = localizer.Split('\n').Where(l => l.Contains("Tenant.GalleryFull] =", StringComparison.Ordinal)).ToList();

        Assert.Equal(2, lines.Count);   // Ukrainian and English
        Assert.All(lines, l => Assert.Contains($" {limit} ", l));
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

            current = Directory.GetParent(current)?.FullName;
        }

        throw new InvalidOperationException("Could not locate the repository root (FlowOS.sln).");
    }
}
