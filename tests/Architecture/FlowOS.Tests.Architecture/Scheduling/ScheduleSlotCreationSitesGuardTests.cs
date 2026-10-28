using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Scheduling;

// INV-SCH-020 (#8950) — an in-person class with no studio names its place, and ScheduleSlot enforces that in the factories the creation commands call.
// A new call site of a factory is a new way to make a class, and whether the rule reaches it is a decision, not an accident: so the call sites are an
// explicit list. Adding one (or removing one) fails here until the list says what the new path is — covered by the rule, a draft checked on opening, or
// exempt with its reason.
public sealed class ScheduleSlotCreationSitesGuardTests
{
    private static readonly Regex Factory = new(
        @"\bScheduleSlot\s*\.\s*(Create|CreateDraft|CreateHostedClass|CreateHistoricalFixture|CreateHostingRequestDraft)\s*\(",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // path (from the repo root) -> factory -> number of calls, and why the path is allowed.
    private static readonly Dictionary<string, Dictionary<string, int>> Allowed = new()
    {
        // The rule applies: Create refuses an in-person class with no studio and no place.
        ["src/Modules/Scheduling/FlowOS.Modules.Scheduling.Application/Commands/CreateScheduleSlotCommand.cs"] = new() { ["Create"] = 1, ["CreateHistoricalFixture"] = 1 },
        ["src/Modules/Scheduling/FlowOS.Modules.Scheduling.Application/Commands/CreateSlotSeriesCommand.cs"] = new() { ["Create"] = 1 },
        // Drafts: a draft is not yet a class; the rule is checked when it is OPENED for booking (EnsureCompleteToOpen).
        ["src/Modules/Scheduling/FlowOS.Modules.Scheduling.Application/Commands/CreateSlotSeriesDraftCommand.cs"] = new() { ["CreateDraft"] = 1 },
        // Tenant-owned, at a hall of the studio: out of the rule. CreateHostingRequestDraft is a request to a studio, which cannot be opened (hosting_request_required).
        ["src/Modules/Scheduling/FlowOS.Modules.Scheduling.Application/Commands/CreateScheduleSlotDraftCommand.cs"] = new() { ["CreateDraft"] = 1, ["CreateHostingRequestDraft"] = 1 },
        ["src/Modules/Scheduling/FlowOS.Modules.Scheduling.Application/Commands/ConfirmSlotHostingRequestCommand.cs"] = new() { ["CreateHostedClass"] = 1 },
        // ConfirmScheduleImportCommand reuses CreateScheduleSlotHandler, so it is the first row.
    };

    [Fact]
    public void EveryScheduleSlotFactoryCallSite_IsOnTheList()
    {
        var root = FindRepoRoot();
        var aggregate = Path.Combine("src", "Modules", "Scheduling", "FlowOS.Modules.Scheduling.Domain", "Entities", "ScheduleSlot.cs");
        var found = new Dictionary<string, Dictionary<string, int>>();

        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Contains("/obj/") || relative.Contains("/bin/") || relative.Replace('/', Path.DirectorySeparatorChar) == aggregate)
                continue;

            foreach (Match match in Factory.Matches(File.ReadAllText(file)))
            {
                var counts = found.TryGetValue(relative, out var existing) ? existing : found[relative] = [];
                counts[match.Groups[1].Value] = counts.GetValueOrDefault(match.Groups[1].Value) + 1;
            }
        }

        var drift = new List<string>();
        foreach (var (path, counts) in found)
            foreach (var (factory, count) in counts)
            {
                var allowed = Allowed.TryGetValue(path, out var known) ? known.GetValueOrDefault(factory) : 0;
                if (count != allowed)
                    drift.Add($"{path}: ScheduleSlot.{factory} x{count}, the list says x{allowed}");
            }

        foreach (var (path, counts) in Allowed)
            foreach (var (factory, allowed) in counts)
                if (!found.TryGetValue(path, out var seen) || seen.GetValueOrDefault(factory) == 0)
                    drift.Add($"{path}: ScheduleSlot.{factory} x0, the list says x{allowed}");

        Assert.True(
            drift.Count == 0,
            "[INV-SCH-020] ScheduleSlot factory call sites differ from the list in this test. Decide how the new path meets the place rule "
            + "(refused at creation, checked when a draft is opened, or exempt with a reason) and update the list:\n  " + string.Join("\n  ", drift));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
