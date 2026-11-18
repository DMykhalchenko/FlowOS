// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// D52-D1 (owner 18.11, #10828 layer 3) — from 1024 px a sheet is the right-hand side panel, and a centred window stays ONLY for a confirmation or a short choice.
/// <c>FlowSheet</c> is the panel by default; a caller that wants the centred window says <c>Centered="true"</c>, and every such call site is named here with its kind.
///
/// The list is a ratchet, not a licence: a new <c>Centered</c> site that is not on it fails the build (draw it as a panel, or put it here with the reason a window is right), and an entry whose
/// site no longer says <c>Centered</c> fails too, so the list names what exists. Two kinds are debts and exist to shrink — <see cref="Kind.Tool"/> (layer 3c: crop, map, time, option picker as steps of
/// the panel) and <see cref="Kind.Stacked"/> (layer 3b: a sheet that opens a sheet becomes a step of one panel) — the other two (<see cref="Kind.Confirmation"/>, <see cref="Kind.ShortChoice"/>)
/// are what the rule keeps.
/// </summary>
public sealed class FlowSheetPresentationGuardTests
{
    private enum Kind
    {
        /// <summary>Confirms or refuses ONE action: at most a reason field and a confirm / cancel pair. D52-D1 keeps the window.</summary>
        Confirmation,

        /// <summary>Picks ONE value from a short list. D52-D1 keeps the window.</summary>
        ShortChoice,

        /// <summary>A self-contained instrument (crop, map, time, option picker, help). Debt: a step of the panel it was opened from (layer 3c).</summary>
        Tool,

        /// <summary>A sheet that is opened over another sheet or over a panel. Debt: a step that replaces the content of the one panel it was opened from (layer 3b; HallRulesSheet is done, SubstitutionHostSheet is the one left).</summary>
        Stacked,
    }

    private static readonly IReadOnlyDictionary<string, (int Count, Kind Kind)> Allowed = new Dictionary<string, (int, Kind)>(StringComparer.Ordinal)
    {
        ["Components/Pages/Platform/Billing/SubscriptionActionSheet.razor"] = (1, Kind.Confirmation),
        ["Components/Pages/Platform/Practitioners/CatalogueHideSheet.razor"] = (1, Kind.Confirmation),
        ["Components/Pages/Platform/Practitioners/OwnDisciplineTakedownSheet.razor"] = (1, Kind.Confirmation),
        ["Components/Pages/Platform/Roles/PlatformRolesPage.razor"] = (1, Kind.Confirmation),
        ["Components/Pages/Platform/Studios/StudioStatusSheet.razor"] = (1, Kind.Confirmation),
        ["Components/Pages/Platform/Users/AccountControlSheet.razor"] = (1, Kind.Confirmation),
        ["Components/Pages/Platform/Users/MergeAccountsSheet.razor"] = (1, Kind.Confirmation),
        ["Components/Pages/Platform/Users/ReleaseEmptyDuplicateSheet.razor"] = (1, Kind.Confirmation),
        ["Components/Pages/Platform/Users/TelegramBindingRevokeSheet.razor"] = (1, Kind.Confirmation),
        ["Components/Pages/Practitioner/StudentMoreSheet.razor"] = (1, Kind.Confirmation),
        ["Components/Pages/Practitioner/VenuesPage.razor"] = (1, Kind.Confirmation),
        ["Components/Pages/Scheduling/EventWizardHost.razor"] = (1, Kind.Confirmation),
        ["Components/Shared/RefundSheet.razor"] = (1, Kind.Confirmation),
        ["Components/Shared/Settings/MyTeachersSettingsBody.razor"] = (1, Kind.Confirmation),
        ["Components/Shared/Settings/TelegramSettingsBody.razor"] = (2, Kind.Confirmation),

        ["Components/Pages/Practitioner/EnrolPlanSheet.razor"] = (1, Kind.ShortChoice),
        ["Components/Pages/Practitioner/InviteClassSheet.razor"] = (1, Kind.ShortChoice),
        ["Components/Pages/Practitioner/PremisesQueueSheet.razor"] = (1, Kind.ShortChoice),
        ["Components/Pages/Practitioner/PremisesUnderNameSheet.razor"] = (1, Kind.ShortChoice),
        ["Components/Pages/Public/PractitionerDirectoryPage.razor"] = (1, Kind.ShortChoice),
        ["Components/Pages/Scheduling/CreateSlotPage.razor"] = (1, Kind.ShortChoice),
        ["Components/Pages/Scheduling/EventWizardChoiceSheet.razor"] = (1, Kind.ShortChoice),
        ["Components/Shared/EventDetail.razor"] = (1, Kind.ShortChoice),
        ["Components/Shared/FlowParticipants.razor"] = (1, Kind.ShortChoice),
        ["Components/Shared/Settings/PaymentsCashAndRefundGroup.razor"] = (1, Kind.ShortChoice),
        ["Components/Shared/SignInWaysSheet.razor"] = (1, Kind.ShortChoice),

        ["Components/Shared/AddressMapPicker.razor"] = (1, Kind.Tool),
        ["Components/Shared/CrossFeedResultsSheet.razor"] = (1, Kind.Tool),
        ["Components/Shared/FlowTimeField.razor"] = (1, Kind.Tool),
        ["Components/Shared/FlowUpload.razor"] = (1, Kind.Tool),
        ["Components/Shared/HelpSheet.razor"] = (1, Kind.Tool),
        ["Components/Shared/OptionPicker.razor"] = (1, Kind.Tool),
        ["Components/Shared/PushHowToSheet.razor"] = (1, Kind.Tool),

        ["Components/Shared/SubstitutionHostSheet.razor"] = (1, Kind.Stacked),
    };

    private static readonly string WebRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    [Fact]
    public void ACenteredSheet_IsAConfirmationAShortChoiceOrAnInstrumentOnTheList()
    {
        var found = CenteredSitesByFile();

        var unlisted = found.Where(f => !Allowed.TryGetValue(f.Key, out var entry) || entry.Count != f.Value)
            .Select(f => $"{f.Key} — {f.Value} centered, list says {(Allowed.TryGetValue(f.Key, out var e) ? e.Count : 0)}")
            .OrderBy(k => k, StringComparer.Ordinal).ToArray();
        Assert.True(unlisted.Length == 0,
            "A FlowSheet says Centered=\"true\" and is not on the list (D52-D1, #10828). From 1024 px a sheet is the right-hand panel; a centred window is only for a confirmation or a short choice. " +
            $"Draw it as a panel (drop Centered), or add it to {nameof(Allowed)} with its kind:{Environment.NewLine}{string.Join(Environment.NewLine, unlisted)}");

        var stale = Allowed.Where(a => !found.TryGetValue(a.Key, out var n) || n != a.Value.Count)
            .Select(a => $"{a.Key} — list says {a.Value.Count}, found {(found.TryGetValue(a.Key, out var n) ? n : 0)}")
            .OrderBy(k => k, StringComparer.Ordinal).ToArray();
        Assert.True(stale.Length == 0,
            $"These entries no longer match a centered FlowSheet — remove or correct them so the list names what exists:{Environment.NewLine}{string.Join(Environment.NewLine, stale)}");
    }

    [Fact]
    public void TheScannerSeesTheShapesItIsMeantTo_AndTheDefaultSheetIsNotCentered()
    {
        var found = CenteredSitesByFile();

        // Positive control: a sheet written Centered, with a lambda that carries a '>' inside a quoted attribute, is counted.
        Assert.True(found.ContainsKey("Components/Shared/Settings/PaymentsCashAndRefundGroup.razor"));

        // Negative control: a sheet that is the panel (a form) is not counted, and a file with no sheet at all is not either.
        Assert.False(found.ContainsKey("Components/Shared/Settings/SecurityPasswordSheet.razor"));
        Assert.False(found.ContainsKey("Components/Shared/FlowSheet.razor"));

        // D52-D1, layer 3b: the hall rules sheet is a panel with its steps swapped in one sheet, so it is NOT centred — and it does hold a FlowSheet, so its absence from the list is a measurement, not an empty scan.
        Assert.False(found.ContainsKey("Components/Pages/Practitioner/HallRulesSheet.razor"));
        Assert.Equal(1, CountTags(File.ReadAllText(Path.Combine(WebRoot, "Components/Pages/Practitioner/HallRulesSheet.razor"))).Total);
        Assert.True(CountTags(File.ReadAllText(Path.Combine(WebRoot, "Components/Shared/Settings/SecurityPasswordSheet.razor"))).Total >= 1);
    }

    private static Dictionary<string, int> CenteredSitesByFile()
    {
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(WebRoot, "*.razor", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(WebRoot, file).Replace('\\', '/');
            if (relative.StartsWith("obj/", StringComparison.Ordinal) || relative.StartsWith("bin/", StringComparison.Ordinal))
                continue;

            var counts = CountTags(File.ReadAllText(file));
            if (counts.Centered > 0)
                found[relative] = counts.Centered;
        }

        return found;
    }

    /// <summary>Reads every opening <c>&lt;FlowSheet</c> tag up to its closing <c>&gt;</c>, skipping a <c>&gt;</c> inside a quoted attribute value (an <c>OnClose="() =&gt; …"</c> lambda), and counts those that carry <c>Centered</c>.</summary>
    private static (int Total, int Centered) CountTags(string source)
    {
        var total = 0;
        var centered = 0;
        var index = 0;
        while ((index = source.IndexOf("<FlowSheet", index, StringComparison.Ordinal)) >= 0)
        {
            var after = index + "<FlowSheet".Length;
            if (after < source.Length && (char.IsLetterOrDigit(source[after]) || source[after] == '.'))
            {
                index = after;
                continue;
            }

            var quote = '\0';
            var end = after;
            for (; end < source.Length; end++)
            {
                var c = source[end];
                if (quote != '\0')
                {
                    if (c == quote)
                        quote = '\0';
                }
                else if (c is '"' or '\'')
                {
                    quote = c;
                }
                else if (c == '>')
                {
                    break;
                }
            }

            var tag = source[after..Math.Min(end, source.Length)];
            total++;
            if (System.Text.RegularExpressions.Regex.IsMatch(tag, @"(^|\s)Centered(\s|=|$)"))
                centered++;

            index = end;
        }

        return (total, centered);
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

        throw new InvalidOperationException("FlowOS.sln was not found above the test binaries.");
    }
}
