using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Platform;

// #4917 — a Pro subscription created without recording what the buyer accepted is a contract with no
// evidence: the offer says "the edition in force at the time of payment governs", and nothing could then
// say which edition that was. #4890 built RecordTermsAcceptance and wired it into the one purchase path
// that exists today, but nothing stops the NEXT purchase path — a future practitioner-side purchase, say
// — from calling Subscription.StartTrial(..., SubscriptionPlan.Pro, ...) directly and skipping it. That
// silent omission is worse than no record at all, per the Task's own "Что НЕ входит": a record that
// exists for SOME buyers and not others cannot say whether a missing one means "no contract" or "recorded
// elsewhere".
//
// GrandfatherProTrialHandler is the one legitimate exception: the cutover backfill has no offer to accept
// and no order to accept it under (see its own file comment). Every OTHER caller of
// Subscription.StartTrial(..., SubscriptionPlan.Pro, ...) must also call RecordTermsAcceptance IN THE SAME
// FILE — text-scan, not a call-graph, matching this repo's OrphanedHandlerGuardTests shape: cheap, and it
// fails loudly the moment a new caller is added rather than requiring anyone to remember the rule.
public sealed class SubscriptionTermsAcceptanceGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // Matches a StartTrial call whose SubscriptionPlan argument is Pro — the only paid tier (DEC-093).
    // Free is never a StartTrial argument (Subscription.cs: the free product is the ABSENCE of a row).
    private static readonly Regex ProStartTrialCall = new(
        @"Subscription\.StartTrial\([^;]*SubscriptionPlan\.Pro", RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex RecordTermsAcceptanceCall = new(
        @"\.RecordTermsAcceptance\(", RegexOptions.Compiled);

    // The one caller allowed to create a Pro subscription with no offer to accept — see its own file
    // comment (#3185, owner ruling 2026-07-21).
    private const string AllowedExceptionFile = "GrandfatherProTrialHandler.cs";

    [Fact]
    public void EveryProSubscriptionCreatedOutsideTheGrandfatherBackfill_RecordsTermsAcceptance()
    {
        var src = Path.Combine(RepoRoot, "src");
        var offenders = new List<string>();
        var sawAnyCall = false;

        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            var content = File.ReadAllText(file);
            if (!ProStartTrialCall.IsMatch(content))
                continue;

            sawAnyCall = true;

            if (Path.GetFileName(file) == AllowedExceptionFile)
                continue;

            if (!RecordTermsAcceptanceCall.IsMatch(content))
                offenders.Add(file);
        }

        // The control: a guard that never matched its own pattern proves nothing. Today there are exactly
        // two call sites (StartSubscriptionPurchaseCommand.cs, GrandfatherProTrialHandler.cs) — the Task's
        // own count — so failing to see even one means the regex stopped matching real code, not that the
        // repository got safer.
        Assert.True(sawAnyCall, "No Subscription.StartTrial(..., SubscriptionPlan.Pro, ...) call was found "
            + "anywhere under src/ — the guard's pattern no longer matches real code (or the sole purchase "
            + "path was removed), so this test is not exercising anything.");

        Assert.True(
            offenders.Count == 0,
            "A path creates a Pro Subscription (Subscription.StartTrial(..., SubscriptionPlan.Pro, ...)) "
            + "without calling RecordTermsAcceptance in the same file, and is not the grandfather backfill "
            + $"({AllowedExceptionFile}). A Pro subscription with no acceptance evidence makes the contract "
            + "unenforceable for that buyer (#4917):\n  " + string.Join("\n  ", offenders));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
