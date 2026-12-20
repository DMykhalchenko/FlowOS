// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture.Docs;

// #9880 — the footer's «Зворотній зв’язок» was seen on production: the standard form is «Зворотний зв’язок». The source already says it
// (fixed in #5892), so the page on production was an older build; this keeps the wrong form out of the Ukrainian copy for good.
public sealed class UkrainianCopyKnownTyposGuardTests
{
    private static readonly (string Wrong, string Right)[] KnownTypos =
    [
        ("Зворотній зв", "Зворотний зв"),
        ("зворотній зв", "зворотний зв"),
    ];

    [Fact]
    public void TheUkrainianResources_DoNotCarryAKnownTypo()
    {
        var resources = Directory.GetFiles(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Resources", "Localization"), "*.uk.resx");
        Assert.True(resources.Length >= 3, $"found only {resources.Length} Ukrainian resource files — the scan is not scanning");

        var found = new List<string>();
        foreach (var file in resources)
        {
            var text = File.ReadAllText(file);
            foreach (var (wrong, right) in KnownTypos.Where(t => text.Contains(t.Wrong, StringComparison.Ordinal)))
            {
                found.Add($"{Path.GetFileName(file)}: «{wrong}…» → «{right}…»");
            }
        }

        Assert.True(found.Count == 0, "Known typo in the Ukrainian copy: " + string.Join("; ", found));
    }

    [Fact]
    public void TheScan_SeesTheCorrectForm_SoAnEmptyMatchIsNotAnEmptyScan()
    {
        var shared = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Resources", "Localization", "PublicResource.uk.resx"));

        Assert.Contains("Зворотний зв", shared, StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
            {
                return current;
            }

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("repo root not found");
    }
}
