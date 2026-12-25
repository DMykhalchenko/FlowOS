using System.Globalization;
using System.Resources;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Web.Components.Pages.Platform.Audit;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The platform-admin audit log (#5973), against <c>docs/ui/pages/platform/audit/spec.md</c>.
/// </summary>
/// <remarks>
/// The assertions a screenshot cannot state: that a Host is refused BEFORE any read (a refused read would
/// itself have been audited), that a truncated list SAYS it is truncated and a complete one says it is complete,
/// that a failed read and a refused audit write are two different messages and neither is «no entries», that
/// changing a filter reads nothing until it is applied, and that a bad filter in the address is refused
/// rather than silently widened.
/// </remarks>
public sealed class AuditLogPageTests : FlowOSTestContext
{
    private static readonly ResourceManager Admin = new(
        "FlowOS.Web.Resources.Localization.AdminResource", typeof(FlowOS.Web.Localization.AdminResource).Assembly);

    private readonly FakeAuditClient _client = new();

    public AuditLogPageTests()
    {
        Services.AddSingleton<IOperatorAuditAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(new Gate(allowed: true));
    }

    [Fact]
    public void Host_IsRefused_AndNothingIsRead()
    {
        Services.AddSingleton<IPlatformAdminGate>(new Gate(allowed: false));
        _client.Page = Page([Entry()]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("au-state", cut.Markup));
        Assert.Contains(Text("Audit.DeniedHeading"), cut.Markup);
        Assert.Empty(cut.FindAll(".au-en"));
        // Reading the log is an audited act: a refused caller must cost no read, or the refusal writes a row.
        Assert.Equal(0, _client.Calls);
    }

    [Fact]
    public void ARow_SaysWhoDidWhatToWhichSubject_AndWhy()
    {
        var studio = Guid.NewGuid();
        var subject = Guid.NewGuid();
        _client.Page = Page([Entry(
            action: OperatorAuditActions.TenantsSuspend, actor: new AuditActorView(AuditActorKind.Operator, Guid.NewGuid(), "olena@example.com"),
            kind: OperatorAuditSubjectKind.Studio, subject: subject, studio: studio, studioName: "Yoga Flow", reason: "unpaid subscription")]);

        var cut = RenderPage();

        var row = cut.WaitForElement(".au-en");
        Assert.Contains(Text("Audit.Action.platform.tenants.suspend"), row.TextContent);
        Assert.Contains("olena@example.com", row.TextContent);
        Assert.Contains("Yoga Flow", row.TextContent);
        Assert.Contains("unpaid subscription", row.TextContent);
        Assert.Contains(subject.ToString("N")[..8], row.TextContent);
        // The full id is on the link, never in running text: the page-canon rule against a raw GUID.
        Assert.DoesNotContain(subject.ToString(), row.TextContent);
    }

    // DEC-306 / D34-A2 — a changing entry shows «було → стало» of its fields, in words, never as a state key.
    [Fact]
    public void AChangingRow_ShowsBeforeAndAfter_InWords()
    {
        _client.Page = Page([Entry(
            action: OperatorAuditActions.TenantsActivate, kind: OperatorAuditSubjectKind.Studio, subject: Guid.NewGuid(), reason: "paid on the 15th",
            changes: [new(OperatorAuditFields.TenantStatus, "Suspended", "Active")])]);

        var cut = RenderPage();

        var line = cut.WaitForElement(".au-en-change");
        Assert.Contains(Text("Audit.Field.tenant.status"), line.TextContent);
        Assert.Equal(Text("Audit.Value.TenantStatus.Suspended"), line.QuerySelector(".au-was")!.TextContent);
        Assert.Equal(Text("Audit.Value.TenantStatus.Active"), line.QuerySelector(".au-now")!.TextContent);
        Assert.DoesNotContain("Suspended", cut.Find(".au-en").TextContent);
    }

    [Fact]
    public void AFlagChange_ReadsYesAndNo_AndAnEntryWithoutChangesShowsNoLine()
    {
        _client.Page = Page([
            Entry(action: OperatorAuditActions.UsersLock, changes: [new(OperatorAuditFields.UserLocked, "false", "true")]),
            Entry(action: OperatorAuditActions.StudiosOpen)]);

        var cut = RenderPage();

        cut.WaitForElement(".au-en-change");
        var change = Assert.Single(cut.FindAll(".au-en-change"));
        Assert.Equal(Text("Audit.Value.false"), change.QuerySelector(".au-was")!.TextContent);
        Assert.Equal(Text("Audit.Value.true"), change.QuerySelector(".au-now")!.TextContent);
    }

    [Fact]
    public void AFieldOrValueWithNoPhrase_ReadsAsNone_NeverAsItsKey()
    {
        _client.Page = Page([Entry(changes: [new(OperatorAuditFields.UserInternal, "maybe", null)])]);

        var cut = RenderPage();

        var line = cut.WaitForElement(".au-en-change");
        Assert.Equal(Text("Audit.None"), line.QuerySelector(".au-was")!.TextContent);
        Assert.DoesNotContain("maybe", line.TextContent);
    }

    [Fact]
    public void ARowsFacts_AreLinksThatNarrowTheList()
    {
        var studio = Guid.NewGuid();
        var actor = Guid.NewGuid();
        _client.Page = Page([Entry(actor: new AuditActorView(AuditActorKind.Operator, actor, "olena@example.com"),
            kind: OperatorAuditSubjectKind.Studio, subject: studio, studio: studio, studioName: "Yoga Flow")]);

        var cut = RenderPage();

        var hrefs = cut.WaitForElements(".au-en a.au-fact").Select(a => a.GetAttribute("href")).ToList();
        Assert.Contains(hrefs, h => h!.Contains($"actor={actor}"));
        Assert.Contains(hrefs, h => h!.Contains($"studio={studio}"));
        Assert.Contains(hrefs, h => h!.Contains($"subject={studio}") && h.Contains("kind=Studio"));
    }

    [Fact]
    public void AnActionWithNoPhrase_RendersAsItsKey_NeverBlank()
    {
        _client.Page = Page([Entry(action: "platform.something.new")]);

        var cut = RenderPage();

        Assert.Contains("platform.something.new", cut.WaitForElement(".au-en-act").TextContent);
    }

    [Fact]
    public void SentinelActors_AreWords_NotIds()
    {
        _client.Page = Page([
            Entry(action: OperatorAuditActions.RetentionSweep, actor: new AuditActorView(AuditActorKind.System, Guid.Empty, null)),
            Entry(actor: new AuditActorView(AuditActorKind.Recorded, Guid.Empty, "seed")),
            Entry(actor: new AuditActorView(AuditActorKind.Operator, Guid.Parse("11111111-2222-3333-4444-555555555555"), null))]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".au-en").Count));
        var rows = cut.FindAll(".au-en").Select(r => r.TextContent).ToList();
        Assert.Contains(Text("Audit.ActorSystem"), rows[0]);
        Assert.Contains(string.Format(CultureInfo.InvariantCulture, Text("Audit.ActorRecorded"), "seed"), rows[1]);
        // An account that no longer resolves is still not anonymous: a short id.
        Assert.Contains("11111111", rows[2]);
    }

    [Fact]
    public void ASearchTerm_IsShownExactlyAsStored()
    {
        _client.Page = Page([Entry(action: OperatorAuditActions.UsersLookup, searchTerm: "+38067***12")]);

        var cut = RenderPage();

        Assert.Contains("+38067***12", cut.WaitForElement(".au-en").TextContent);
    }

    [Fact]
    public void ATruncatedList_SaysSo_AndOffersTheNextPage()
    {
        _client.Page = Page(Enumerable.Range(0, 3).Select(_ => Entry()).ToList(), hasMore: true);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".au-en").Count));
        Assert.Contains(Text("Audit.MoreHint"), cut.Find(".au-more").TextContent);
        Assert.Contains(string.Format(CultureInfo.InvariantCulture, Text("Audit.RangeMore"), 1, 3), cut.Find(".au-sub").TextContent);
        var next = Assert.Single(cut.FindAll("nav.au-pager a.au-key"));
        Assert.Contains($"skip={OperatorAuditAdminClient.PageSize}", next.GetAttribute("href"));
    }

    [Fact]
    public void APageTurn_StaysInsideTheSnapshot_ButNarrowingTakesAFreshOne()
    {
        var asOf = new DateTimeOffset(2026, 9, 21, 15, 0, 0, TimeSpan.Zero);
        var studio = Guid.NewGuid();
        _client.Page = Page([Entry(kind: OperatorAuditSubjectKind.Studio, subject: studio, studio: studio, studioName: "Yoga Flow")], hasMore: true, asOf: asOf);

        var cut = RenderPage();

        var next = cut.WaitForElement("nav.au-pager a.au-key").GetAttribute("href")!;
        // Every load writes a view entry at the top of a newest-first log: without the anchor, the previous
        // page's last row is pushed onto the next page on every turn.
        Assert.Contains($"asof={asOf.UtcTicks}", next);
        Assert.Contains($"skip={OperatorAuditAdminClient.PageSize}", next);
        // Narrowing is a NEW list, so it must not inherit the old snapshot.
        var narrow = cut.FindAll(".au-en a.au-fact").Select(a => a.GetAttribute("href")!).ToList();
        Assert.NotEmpty(narrow);
        Assert.All(narrow, h => Assert.DoesNotContain("asof=", h));
    }

    [Fact]
    public void TheSnapshotInTheAddress_ReachesTheQuery()
    {
        var asOf = new DateTimeOffset(2026, 9, 21, 15, 0, 0, TimeSpan.Zero);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/platform/audit?skip=50&asof={asOf.UtcTicks}");
        _client.Page = Page([Entry()], skip: 50, asOf: asOf);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(1, _client.Calls));
        Assert.Equal(asOf, _client.LastAsOf);
        Assert.Equal(50, _client.LastSkip);
    }

    [Fact]
    public void TheLastPage_SaysTheListIsComplete_AndOffersOnlyBack()
    {
        _client.Page = Page(Enumerable.Range(0, 2).Select(_ => Entry()).ToList(), hasMore: false, skip: OperatorAuditAdminClient.PageSize);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".au-en").Count));
        Assert.Contains(Text("Audit.CompleteHint"), cut.Find(".au-more").TextContent);
        var first = OperatorAuditAdminClient.PageSize + 1;
        Assert.Contains(string.Format(CultureInfo.InvariantCulture, Text("Audit.RangeComplete"), first, first + 1), cut.Find(".au-sub").TextContent);
        var only = Assert.Single(cut.FindAll("nav.au-pager a.au-key"));
        Assert.Equal(Text("Audit.Prev"), only.TextContent.Trim());
    }

    [Fact]
    public void AFailedRead_IsAnError_NotANoEntriesState()
    {
        _client.Error = OperatorAuditAdminClient.ErrorReadFailed;

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains(Text("Audit.ErrorBody"), cut.Markup));
        Assert.DoesNotContain(Text("Audit.EmptyHeading"), cut.Markup);
        Assert.DoesNotContain(Text("Audit.EmptyFilteredHeading"), cut.Markup);
        Assert.Empty(cut.FindAll(".au-en"));
        Assert.NotEmpty(cut.FindAll("button.au-key"));
    }

    [Fact]
    public void ARefusedAuditWrite_HasItsOwnMessage_AndShowsNoRows()
    {
        _client.Error = OperatorAuditAdminClient.ErrorAuditFailed;

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains(Text("Audit.AuditFailed"), cut.Markup));
        Assert.DoesNotContain(Text("Audit.ErrorBody"), cut.Markup);
        Assert.Empty(cut.FindAll(".au-en"));
    }

    [Fact]
    public void AFilteredListWithNoRows_SaysTheConditionsMatchedNothing()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/platform/audit?action=platform.roles.grant");
        _client.Page = Page([]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains(Text("Audit.EmptyFilteredHeading"), cut.Markup));
        Assert.Contains(Text("Audit.Action.platform.roles.grant"), cut.Find(".au-applied").TextContent);
    }

    [Fact]
    public void TheFilterInTheAddress_ReachesTheQuery_WithStudioLocalDays()
    {
        var studio = Guid.NewGuid();
        var actor = Guid.NewGuid();
        Services.GetRequiredService<NavigationManager>().NavigateTo(
            $"/platform/audit?action=platform.tenants.suspend&kind=Studio&studio={studio}&actor={actor}&from=2026-09-01&to=2026-09-05&skip=50");
        _client.Page = Page([Entry()], skip: 50);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(1, _client.Calls));
        var filter = _client.LastFilter!;
        Assert.Equal(OperatorAuditActions.TenantsSuspend, filter.Action);
        Assert.Equal(OperatorAuditSubjectKind.Studio, filter.SubjectKind);
        Assert.Equal(studio, filter.StudioId);
        Assert.Equal(PlatformActorId.From(actor), filter.Actor);
        Assert.Equal(50, _client.LastSkip);
        // «По» is inclusive for the operator: it is sent as the start of the NEXT studio day.
        Assert.Equal(StudioClock.StartOfDay(new DateTime(2026, 9, 1)), filter.FromUtc);
        Assert.Equal(StudioClock.EndOfDayExclusive(new DateTime(2026, 9, 5)), filter.ToUtc);
    }

    // #11449 L4: the action picker lists the phrases the operator reads in alphabetical order, not the order the constants happen to be declared in.
    [Fact]
    public void TheActionPicker_ListsThePhrasesInAlphabeticalOrder_NotInDeclarationOrder()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("uk");
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            _client.Page = Page([Entry()]);
            var cut = RenderPage();

            cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("form.au-filters .op-field")));
            cut.FindAll("form.au-filters .op-field")[0].QuerySelector(".op-sheet-trigger")!.Click();
            var phrases = cut.FindAll(".op-pop-opt, .op-sheet-opt").Select(o => o.TextContent.Trim()).ToList();

            Assert.True(phrases.Count > AuditActionCatalog.Keys.Count / 2, string.Join(" | ", phrases));
            Assert.Equal(phrases.OrderBy(p => p, StringComparer.Create(new CultureInfo("uk"), ignoreCase: true)).ToList(), phrases);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUi;
        }
    }

    // The filters are pickers now (D47-L1 / D47-P1): a picker opens from its trigger and lists its options,
    // a date field opens a calendar whose view starts on the month the field already holds.
    private static void PickOption(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, int fieldIndex, string label)
    {
        cut.FindAll("form.au-filters .op-field")[fieldIndex].QuerySelector(".op-sheet-trigger")!.Click();
        var row = cut.FindAll(".op-pop-opt, .op-sheet-opt").First(o => o.TextContent.Trim() == label);
        (row.QuerySelector("button") ?? row).Click();
    }

    private static void PickDay(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, int fieldIndex, int day)
    {
        cut.FindAll(".dtf-trigger")[fieldIndex].Click();
        cut.FindAll(".dtf-day").First(d => !d.ClassList.Contains("dtf-day--other") && d.TextContent.Trim() == day.ToString()).Click();
    }

    [Fact]
    public void ChangingAFilter_ReadsNothing_OnlyApplyingDoes()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/platform/audit?from=2026-09-05");
        _client.Page = Page([Entry()]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(1, _client.Calls));

        PickOption(cut, 0, Text("Audit.Action." + OperatorAuditActions.TenantsSuspend));
        PickDay(cut, 0, 1);
        // Every load is an audited read: a re-query per selection would write a row per fiddle.
        Assert.Equal(1, _client.Calls);

        cut.Find("form.au-filters").Submit();

        var uri = Services.GetRequiredService<NavigationManager>().Uri;
        Assert.Contains("action=platform.tenants.suspend", uri);
        Assert.Contains("from=2026-09-01", uri);
    }

    [Fact]
    public void ARangeThatEndsBeforeItStarts_IsRefused_AndNothingIsRead()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/platform/audit?from=2026-09-10&to=2026-09-20");
        _client.Page = Page([Entry()]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(1, _client.Calls));

        PickDay(cut, 1, 1);
        cut.Find("form.au-filters").Submit();

        Assert.Contains(Text("Audit.InvalidRange"), cut.Markup);
        Assert.Equal(1, _client.Calls);
    }

    [Fact]
    public void TheFilters_RenderNoNativeSelectOrDateInput()
    {
        _client.Page = Page([Entry()]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(1, _client.Calls));

        Assert.Empty(cut.FindAll("form.au-filters select, form.au-filters input[type=date]"));
        Assert.Equal(2, cut.FindAll("form.au-filters .op-field").Count);
        Assert.Equal(2, cut.FindAll("form.au-filters .dtf-trigger").Count);
    }

    [Theory]
    [InlineData("studio=not-a-guid")]
    [InlineData("kind=NotAKind")]
    [InlineData("from=yesterday")]
    [InlineData("skip=-5")]
    [InlineData("asof=yesterday")]
    public void ABadFilterInTheAddress_IsRefused_NotSilentlyWidened(string query)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/platform/audit?" + query);
        _client.Page = Page([Entry()]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        // Dropping the bad condition would show a WIDER list than was asked for, and read as the narrow one.
        Assert.Equal(0, _client.Calls);
        Assert.Empty(cut.FindAll(".au-en"));
    }

    [Fact]
    public void EveryActionAndSubjectKind_HasAPhrase_InBothLanguages()
    {
        var keys = AuditActionCatalog.Keys.Select(k => "Audit.Action." + k)
            .Concat(Enum.GetNames<OperatorAuditSubjectKind>().Select(k => "Audit.Kind." + k)).ToList();
        Assert.NotEmpty(AuditActionCatalog.Keys);

        // "" is the neutral (English) set: asked for as "en" it is there only after another test has loaded it (#11846).
        foreach (var culture in new[] { "", "uk" })
        {
            // tryParents: false — a key missing from the uk set would otherwise be answered by the neutral
            // one, and the check would pass for a page that shows English in a Ukrainian UI.
            var set = Admin.GetResourceSet(CultureInfo.GetCultureInfo(culture), createIfNotExists: true, tryParents: false);
            Assert.NotNull(set);
            var missing = keys.Where(k => string.IsNullOrWhiteSpace(set.GetString(k))).ToList();
            Assert.True(missing.Count == 0, $"{culture}: no phrase for {string.Join(", ", missing)}");
        }
    }

    [Fact]
    public void TheActionCatalog_IsEveryConstantOnOperatorAuditActions()
    {
        var declared = typeof(OperatorAuditActions).GetFields()
            .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();

        Assert.NotEmpty(declared);
        Assert.Equal(declared, AuditActionCatalog.Keys.ToHashSet());
    }

    private static string Text(string key) => Admin.GetString(key, CultureInfo.GetCultureInfo("en"))!;

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<AuditLogPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
            "test"))));

    private static AuditPageView Page(IReadOnlyList<AuditEntryView> items, bool hasMore = false, int skip = 0, DateTimeOffset? asOf = null)
        => new(items, hasMore, skip, asOf ?? new DateTimeOffset(2026, 9, 21, 15, 0, 0, TimeSpan.Zero));

    private static AuditEntryView Entry(
        string action = OperatorAuditActions.TenantsSuspend,
        AuditActorView? actor = null,
        OperatorAuditSubjectKind? kind = null,
        Guid? subject = null,
        Guid? studio = null,
        string? studioName = null,
        string? reason = null,
        string? searchTerm = null,
        IReadOnlyList<OperatorAuditFieldChange>? changes = null) => new(
            Guid.NewGuid(), action, DateTimeOffset.UtcNow,
            actor ?? new AuditActorView(AuditActorKind.Operator, Guid.NewGuid(), "operator@example.com"),
            kind, subject, studio, studioName, reason, searchTerm, changes);

    private sealed class Gate(bool allowed) : IPlatformAdminGate
    {
        public Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask) => IsPlatformAdminAsync(authenticationStateTask);

        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask) => Task.FromResult(allowed);
    }

    private sealed class FakeAuditClient : IOperatorAuditAdminClient
    {
        public AuditPageView Page { get; set; } = new([], false, 0, DateTimeOffset.UtcNow);
        public string? Error { get; set; }
        public int Calls { get; private set; }
        public OperatorAuditFilter? LastFilter { get; private set; }
        public int LastSkip { get; private set; }
        public DateTimeOffset? LastAsOf { get; private set; }

        public Task<AuditLogResult<AuditPageView>> ListAsync(
            OperatorContext operatorContext, OperatorAuditFilter filter, int skip, DateTimeOffset? asOfUtc, CancellationToken cancellationToken)
        {
            Calls++;
            LastAsOf = asOfUtc;
            LastFilter = filter;
            LastSkip = skip;
            return Task.FromResult(Error is null
                ? AuditLogResult<AuditPageView>.Success(Page)
                : AuditLogResult<AuditPageView>.Fail(Error));
        }
    }
}
