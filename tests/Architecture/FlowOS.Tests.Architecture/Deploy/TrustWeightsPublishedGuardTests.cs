// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;

namespace FlowOS.Tests.Architecture.Deploy;

/// <summary>
/// Constitution III-B.1 (#12542 item 6): every act weight is published. The publication is
/// <c>docs/product/trust-weights.md</c> and its Ukrainian twin; this guard holds them to the file production loads, so a
/// value cannot change in <c>config/trust/weights.neutral-v1.json</c> while the published table still shows the old one.
/// It checks every <c>baseDelta</c> row (key and signed value, with the minus sign the pages use), the multiplier and
/// the version name. It cannot check that the prose explaining a weight is still true; that stays with the reviewer.
/// </summary>
public sealed class TrustWeightsPublishedGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    public static readonly TheoryData<string> Publications = new()
    {
        "docs/product/trust-weights.md",
        "docs/product/trust-weights.uk.md",
    };

    [Theory]
    [MemberData(nameof(Publications))]
    public void EveryWeightInTheFile_IsPublishedWithItsValue(string page)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot, page));
        using var weights = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot, "config", "trust", "weights.neutral-v1.json")));
        var root = weights.RootElement;

        var missing = root.GetProperty("baseDelta").EnumerateObject()
            .Select(p => Row(p.Name, p.Value.GetInt32()))
            .Where(row => !text.Contains(row, StringComparison.Ordinal))
            .ToList();
        var multiplier = "`" + root.GetProperty("multiplier").GetDouble().ToString("0.0", CultureInfo.InvariantCulture) + "`";
        if (!text.Contains(multiplier, StringComparison.Ordinal))
            missing.Add($"multiplier {multiplier}");
        var version = root.GetProperty("weightVersion").GetString()!;
        if (!text.Contains(version, StringComparison.Ordinal))
            missing.Add($"weightVersion {version}");

        Assert.True(missing.Count == 0,
            $"{page} does not publish what config/trust/weights.neutral-v1.json holds (Constitution III-B.1): "
            + string.Join("; ", missing) + ". Update the page and its twin in the same PR as the file.");
    }

    // The control: the row check can say «no» — a changed value or an absent key is not found.
    [Fact]
    public void TheRowCheck_CanFail()
    {
        var page = "| `AttendanceConfirmed` | +1 | text |";
        Assert.Contains(Row("AttendanceConfirmed", 1), page, StringComparison.Ordinal);
        Assert.DoesNotContain(Row("AttendanceConfirmed", 2), page, StringComparison.Ordinal);
        Assert.DoesNotContain(Row("AttendanceConfirmed", -1), page, StringComparison.Ordinal);
        Assert.DoesNotContain(Row("NoShow", 1), page, StringComparison.Ordinal);
    }

    private static string Row(string key, int value) =>
        $"| `{key}` | {(value > 0 ? "+" + value : value < 0 ? "−" + (-value) : "0")} |";

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
