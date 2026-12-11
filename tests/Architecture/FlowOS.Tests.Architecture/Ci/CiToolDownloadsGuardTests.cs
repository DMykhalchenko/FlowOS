// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Ci;

/// <summary>
/// FlowOS#12611 (A). The `ci` job installs its lint tools from their GitHub releases, cache first, each download checked against
/// a sha256 that dev.ps1 owns — not from the PowerShell Gallery or PyPI, whose outages turned `ci` red (2026-12-11: «No match was
/// found» for PSScriptAnalyzer). This guard keeps it that way: no step installs from a package gallery, every step that downloads
/// with curl also verifies a digest, and every pin the workflow reads out of dev.ps1 resolves there to one well-formed value.
/// </summary>
public sealed class CiToolDownloadsGuardTests
{
    // A step starts at `- name:` or `- uses:` under `steps:`; the six-space indent is the job's step list in ci.yml.
    private static readonly Regex StepStart = new(@"^      - ", RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex GalleryInstall = new(
        @"\b(Install-Module|Install-PSResource|pipx\s+install|pip3?\s+install|uv\s+tool\s+install)\b", RegexOptions.Compiled);

    private static readonly Regex Download = new(@"\bcurl\b[^\n]*", RegexOptions.Compiled);

    private static readonly Regex DigestCheck = new(@"sha256sum\s+-c|Get-FileHash", RegexOptions.Compiled);

    // `Pin '<regex>' '<what>'` in the "Resolve tool pins" step.
    private static readonly Regex PinCall = new(@"\bPin\s+'(?<pattern>[^']+)'", RegexOptions.Compiled);

    [Fact]
    public void NoCiStepInstallsFromAPackageGallery()
    {
        var offenders = Steps(ReadCi()).Where(s => GalleryInstall.IsMatch(Code(s))).Select(FirstLine).ToList();

        Assert.True(offenders.Count == 0,
            "A ci step installs from a package gallery; take the tool from its GitHub release, pinned in dev.ps1 with its sha256:"
            + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void EveryCiStepThatDownloadsVerifiesADigest()
    {
        var downloading = Steps(ReadCi()).Where(s => Download.IsMatch(Code(s))).ToList();
        var offenders = downloading.Where(s => !DigestCheck.IsMatch(Code(s))).Select(FirstLine).ToList();

        Assert.NotEmpty(downloading);
        Assert.True(offenders.Count == 0,
            "A ci step downloads with curl and does not check a sha256 in the same step:"
            + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void EveryPinTheWorkflowReadsResolvesInDevPs1()
    {
        var root = FindRepoRoot();
        var dev = File.ReadAllLines(Path.Combine(root, "dev.ps1"));
        var patterns = PinCall.Matches(ReadCi()).Select(m => m.Groups["pattern"].Value).ToList();
        var offenders = new List<string>();

        foreach (var pattern in patterns)
        {
            var regex = new Regex(pattern);
            var values = dev.Select(l => regex.Match(l)).Where(m => m.Success).Select(m => m.Groups[1].Value).ToList();
            if (values.Count != 1)
                offenders.Add($"`{pattern}` matches {values.Count} line(s) of dev.ps1, not one");
            else if (pattern.Contains("{64}", StringComparison.Ordinal) && !Regex.IsMatch(values[0], "^[0-9a-f]{64}$"))
                offenders.Add($"`{pattern}` resolves to `{values[0]}`, not a sha256");
        }

        Assert.True(patterns.Count >= 6, $"expected the six pins of the Resolve tool pins step, found {patterns.Count}");
        Assert.True(offenders.Count == 0, string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void TheGuardCanSayNo()
    {
        const string ci = """
                  - name: Install a tool unverified
                    run: curl -fsSL https://example.invalid/tool -o tool
                  - name: Install a module from the gallery
                    run: Install-Module Something -Force
                  - name: Install a verified tool
                    run: |
                      curl -fsSL https://example.invalid/tool -o tool
                      echo "abc  tool" | sha256sum -c -
            """;

        var steps = Steps(ci).ToList();
        Assert.Equal(3, steps.Count);
        Assert.DoesNotMatch(DigestCheck, Code(steps[0]));
        Assert.Matches(GalleryInstall, Code(steps[1]));
        Assert.Matches(GalleryInstall, "pipx install ruff");
        Assert.Matches(Download, Code(steps[2]));
        Assert.Matches(DigestCheck, Code(steps[2]));
        Assert.DoesNotMatch(GalleryInstall, Code("""
                  - name: Install ruff
                    # was an unpinned `pipx install ruff` from PyPI
                    run: echo ok
            """));
    }

    private static string ReadCi() => File.ReadAllText(Path.Combine(FindRepoRoot(), ".github", "workflows", "ci.yml"));

    private static IEnumerable<string> Steps(string workflow)
    {
        var starts = StepStart.Matches(workflow).Select(m => m.Index).ToList();
        for (var i = 0; i < starts.Count; i++)
        {
            var end = i + 1 < starts.Count ? starts[i + 1] : workflow.Length;
            yield return workflow[starts[i]..end];
        }
    }

    // A step's text without its comment lines, so a comment that names an old command is not read as the command.
    private static string Code(string step)
        => string.Join('\n', step.Split('\n').Where(l => !l.TrimStart().StartsWith('#')));

    private static string FirstLine(string step) => step.Split('\n')[0].Trim();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
