// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture.Docs;

// #7467 (DEC-272, D25-K7) — three lines said «борг» / «заборгованість» about rent, a subscription and an unpaid class. They are rephrased
// by meaning; this keeps the three phrases from coming back. The ratified debt mechanic (DebtDetail, «Скасувати борг», #9386) keeps its own
// word, so the scan names the removed phrases (case-insensitive, «заборгован» covers every form) and does not ban «борг».
public sealed class UkrainianCopyDebtWordGuardTests
{
    private static readonly string[] RemovedPhrases =
    [
        "боргів з оренди",
        "заборгован",
        "борг лишається за учнем",
    ];

    [Fact]
    public void TheUkrainianResources_DoNotCarryTheRemovedDebtPhrases()
    {
        var resources = Directory.GetFiles(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Resources", "Localization"), "*.uk.resx");
        Assert.True(resources.Length >= 3, $"found only {resources.Length} Ukrainian resource files — the scan is not scanning");

        var found = resources
            .SelectMany(file => RemovedPhrases
                .Where(phrase => File.ReadAllText(file).Contains(phrase, StringComparison.OrdinalIgnoreCase))
                .Select(phrase => $"{Path.GetFileName(file)}: «{phrase}»"))
            .ToList();

        Assert.True(found.Count == 0, "Removed debt wording is back in the Ukrainian copy: " + string.Join("; ", found));
    }

    [Fact]
    public void TheScan_SeesTheReplacementLine_SoAnEmptyMatchIsNotAnEmptyScan()
    {
        var admin = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Resources", "Localization", "AdminResource.uk.resx"));

        Assert.Contains("Неоплаченої оренди немає", admin, StringComparison.Ordinal);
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
