using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #10733 (audit D52-N15, class К3): every touch target is ≥ 44 px (component-canon §1, frontend-ux Step 4). The controls the audit measured below that are listed here, each with the file that styles it,
// and each must keep one of the two ways the canon allows: a `min-height` of at least 44 px on its own rule, or an `::after` that grows the hit area past the drawn shape (`position: absolute; inset: …`).
// The list is the audit's, not a census of every control — a new control joins it when it is found short.
public sealed partial class TouchTargetFloorGuardTests
{
    private const string Pages = "src/Web/FlowOS.Web/Components/Pages/";

    public static TheoryData<string, string> AuditedControls() => new()
    {
        { Pages + "Admin/Demand/DemandPage.razor.css", ".dem-pill" },
        { Pages + "Admin/Shop/ProductListPage.razor.css", ".shp-issue" },
        { Pages + "Admin/Shop/ProductListPage.razor.css", ".shp-chip" },
        { Pages + "Admin/Shop/ProductListPage.razor.css", ".shp-add" },
        { Pages + "Admin/Shop/PlaceOrderPage.razor.css", ".flow-line-items-group ::deep .flow-line-item-remove" },
        { Pages + "Scheduling/ImportSchedulePage.razor.css", ".imp-fix" },
        { Pages + "Scheduling/ImportSchedulePage.razor.css", ".imp-back" },
        { Pages + "Scheduling/EventWizardDaysPicker.razor.css", ".wzdy-pill" },
        { Pages + "Scheduling/EventWizardDaysPicker.razor.css", ".wzdy-chip" },
        { Pages + "Scheduling/EventWizardDaysPicker.razor.css", ".wzdy-cell" },
        { "src/Web/FlowOS.Web.UI/Components/Pages/Scheduling/EventWizardWhereStep.razor.css", ".wzd-rent-find" },
        { Pages + "Account/SignInPage.razor.css", ".auth-prov" },
        { Pages + "Account/SignInPage.razor.css", ".auth-foot ::deep a" },
        { Pages + "Notifications/NotificationsPage.razor.css", ".mn-mark-all" },
        { "src/Web/FlowOS.Web.UI/Components/Pages/Notifications/ChatSearchField.razor.css", ".cs-clear" },
        { "src/Web/FlowOS.Web.UI/Components/Pages/Notifications/ChatSearchBar.razor.css", ".cs-key" },
        { Pages + "Feedback/MeFeedbackPage.razor.css", ".mf-chip" },
        { "src/Web/FlowOS.Web.UI/Components/Pages/Payments/TerminalChargeReturnPage.razor.css", ".tcr-action" },
        { Pages + "Practitioner/TeacherStudentsPage.razor.css", ".ts-flag" },
        { Pages + "Practitioner/TeacherStudentsPage.razor.css", ".ts-desk-tab" },
        { Pages + "Practitioner/VenuesPage.razor.css", ".ven-add" },
        { Pages + "Practitioner/VenuesPage.razor.css", ".ven-tag-rm" },
        { Pages + "Practitioner/VenuesPage.razor.css", ".ven-tag-add" },
        { Pages + "Practitioner/VenuesPage.razor.css", ".ven-norent-pro" },
        { Pages + "Practitioner/VenuesPage.razor.css", ".ven-norent-rules" },
        { Pages + "Practitioner/FindSpacePage.razor.css", ".fsp-pill" },
        { "src/Web/FlowOS.Web.UI/Components/Pages/Practitioner/EditProfilePage.razor.css", ".pge-hero-arrow" },
        { Pages + "Practitioner/ContentHub/CreatePlatformContentPage.razor.css", ".ch-back" },
        { Pages + "Practitioner/ContentHub/EditPlatformContentPage.razor.css", ".ch-back" },
        { Pages + "Practitioner/ContentHub/EditPlatformContentPage.razor.css", ".ch-seo > summary" },
        { Pages + "Public/ClassCataloguePage.razor.css", ".cc-chip" },
        { Pages + "Public/StudioClassesPage.razor.css", ".cls-page-btn" },
        { Pages + "Public/DataDeletionPage.razor.css", ".dd-link" },
        { Pages + "Public/BookingPage.razor.css", ".bk-guest-signin-hint" },
        { Pages + "Public/VenuelessBookingPage.razor.css", ".vlb-signin-hint" },
        { Pages + "Public/VenuelessBookingPage.razor.css", ".vlb-back" },
        { Pages + "Platform/Integrations/IntegrationsOperabilityPage.razor.css", ".ig-retry" },
        { Pages + "Platform/Notifications/NotificationsOperabilityPage.razor.css", ".nf-retry" },
        { Pages + "Platform/Metrics/MetricsPage.razor.css", ".mt-retry" },
        { Pages + "Platform/Outbox/StuckOutboxPage.razor.css", ".ox-retry" },
        { Pages + "Platform/Feedback/FeedbackQueuePage.razor.css", ".fb-chip" },
    };

    [Theory]
    [MemberData(nameof(AuditedControls))]
    public void TheControlKeepsA44PxHitArea(string relativePath, string selector)
    {
        var css = File.ReadAllText(Path.Combine(FindRepoRoot(), relativePath));

        Assert.True(
            HasHitArea(css, selector),
            $"{relativePath}: `{selector}` has neither a `min-height` of at least 44px on its own rule nor an `{selector}::after {{ position: absolute; inset: … }}` that grows its hit area "
            + "(component-canon §1: touch target ≥ 44 px; audit D52-N15 class К3).");
    }

    [Fact]
    public void TheGuardSeesAShortControl_SoItsSilenceMeansSomething()
    {
        Assert.False(HasHitArea(".a-pill { height: 34px; }", ".a-pill"));
        Assert.False(HasHitArea(".a-pill {\n    min-height: 36px;\n}", ".a-pill"));
        Assert.False(HasHitArea(".a-pill::after { content: \"\"; }", ".a-pill"));
        Assert.True(HasHitArea(".a-pill {\n    min-height: 44px;\n}", ".a-pill"));
        Assert.True(HasHitArea(".a-pill { height: 34px; }\n.a-pill::after { content: \"\"; position: absolute; inset: -5px 0; }", ".a-pill"));
        Assert.True(HasHitArea(".a-pill, .a-chip { height: 36px; }\n.a-pill::after, .a-chip::after { content: \"\"; position: absolute; inset: -4px -2px; }", ".a-chip"));
    }

    private static bool HasHitArea(string css, string selector)
    {
        foreach (Match rule in Rules().Matches(Comments().Replace(css, string.Empty)))
        {
            var selectors = rule.Groups["sel"].Value.Split(',', StringSplitOptions.TrimEntries);
            var body = rule.Groups["body"].Value;

            if (selectors.Contains(selector) && MinHeight().Match(body) is { Success: true } mh && int.Parse(mh.Groups["px"].Value) >= 44)
                return true;

            if (selectors.Contains(selector + "::after") && AbsoluteInset().IsMatch(body))
                return true;
        }

        return false;
    }

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"(?<sel>[^{}]+)\{(?<body>[^{}]*)\}")]
    private static partial Regex Rules();

    [GeneratedRegex(@"(?<![\w-])min-height\s*:\s*(?<px>\d+)px")]
    private static partial Regex MinHeight();

    [GeneratedRegex(@"position\s*:\s*absolute[^}]*inset\s*:|inset\s*:[^}]*position\s*:\s*absolute")]
    private static partial Regex AbsoluteInset();

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test binaries.");
    }
}
