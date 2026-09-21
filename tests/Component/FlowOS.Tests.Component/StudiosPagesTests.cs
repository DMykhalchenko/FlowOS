using System.Security.Claims;
using FlowOS.Modules.Payments.Application.PlatformAdmin;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Components.Pages.Platform.Studios;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The platform-admin studio directory and detail (#5978), against <c>docs/ui/pages/platform/studios/spec.md</c>.
/// </summary>
/// <remarks>
/// What a screenshot cannot state: a Host is refused BEFORE any data call; a search runs on submit, not per
/// keystroke (each one is audited); a failed audit write shows NO rows; an unknown studio is «not found», not
/// an empty record; and a studio with no recorded status change says «no change recorded», never «none».
/// </remarks>
public sealed class StudiosPagesTests : FlowOSTestContext
{
    private readonly FakeStudiosAdminClient _client = new();

    public StudiosPagesTests()
    {
        Services.AddSingleton<IStudiosAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(new Gate(allowed: true));
    }

    [Fact]
    public void Host_IsRefused_AndNoStudioIsEverRead()
    {
        Services.AddSingleton<IPlatformAdminGate>(new Gate(allowed: false));

        var cut = RenderDirectory();

        cut.WaitForAssertion(() => Assert.Contains("sd-state", cut.Markup));
        Assert.Equal(0, _client.ListCalls);
        Assert.Empty(cut.FindAll("input.sd-fld-in"));
    }

    [Fact]
    public void Host_IsRefused_OnTheDetailToo_AndNothingIsOpened()
    {
        Services.AddSingleton<IPlatformAdminGate>(new Gate(allowed: false));

        var cut = RenderDetail(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("sd-state", cut.Markup));
        Assert.Equal(0, _client.GetCalls);
    }

    [Fact]
    public void TheDirectory_GroupsByStatus_SuspendedFirst_AndOmitsEmptyGroups()
    {
        _client.Page = Page(
            Item("Дзеркало", TenantStatus.Suspended), Item("Потік", TenantStatus.Active), Item("Yoga Room", TenantStatus.Active));

        var cut = RenderDirectory();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("a.sd-row").Count));
        var headings = cut.FindAll("h2.sd-group").Select(h => h.TextContent).ToList();
        Assert.Equal(2, headings.Count);
        Assert.Contains("Suspended", headings[0], StringComparison.Ordinal);
        Assert.Contains("Active", headings[1], StringComparison.Ordinal);
        Assert.DoesNotContain(headings, h => h.Contains("Deactivated", StringComparison.Ordinal));
    }

    [Fact]
    public void ADirectoryRow_ShowsTheOwnerCount_NeverAnOwner()
    {
        _client.Page = Page(Item("Потік", TenantStatus.Active, owners: 2));

        var cut = RenderDirectory();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.sd-row")));
        var row = cut.Find("a.sd-row");
        Assert.Contains("owners: 2", row.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("@", row.TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("a.sd-row button"));
    }

    [Fact]
    public void LoadingTheDirectory_WithNoTerm_ReadsOnce_AndIsNotASearch()
    {
        var cut = RenderDirectory();

        cut.WaitForAssertion(() => Assert.Equal(1, _client.ListCalls));
        Assert.Null(_client.LastTerm);
    }

    [Fact]
    public void TypingInTheSearchField_SearchesNothing_OnlySubmittingDoes()
    {
        var cut = RenderDirectory();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.sd-fld-in")));
        var callsAfterLoad = _client.ListCalls;

        cut.Find("input.sd-fld-in").Input("olena@example.com");
        Assert.Equal(callsAfterLoad, _client.ListCalls);

        cut.Find("form.sd-fld").Submit();

        cut.WaitForAssertion(() => Assert.Equal(callsAfterLoad + 1, _client.ListCalls));
        Assert.Equal("olena@example.com", _client.LastTerm);
    }

    [Fact]
    public void AFailedAuditWrite_ShowsNoStudios_AndSaysWhy()
    {
        _client.List = StudiosResult<StudioPage>.Fail(StudiosAdminClient.ErrorAuditFailed);

        var cut = RenderDirectory();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Empty(cut.FindAll("a.sd-row"));
    }

    [Fact]
    public void ASearchWithNoMatch_SaysWhatWasSearched_AndIsNotAnError()
    {
        _client.Page = Page();

        var cut = RenderDirectory();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input.sd-fld-in")));
        cut.Find("input.sd-fld-in").Input("nobody");
        cut.Find("form.sd-fld").Submit();

        cut.WaitForAssertion(() => Assert.Contains("No studios match this search", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("owner", cut.Find(".sd-state").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("flow-inline-message-error", cut.Markup);
    }

    [Fact]
    public void ACappedDirectory_SaysItIsCapped_AndOffersMore()
    {
        _client.Page = new StudioPage([Item("Потік", TenantStatus.Active)], 120, new Dictionary<TenantStatus, int> { [TenantStatus.Active] = 120 });

        var cut = RenderDirectory();

        cut.WaitForAssertion(() => Assert.Contains("showing 1 of 120", cut.Markup, StringComparison.Ordinal));
        Assert.NotEmpty(cut.FindAll("button.sd-more"));
    }

    [Fact]
    public void AFailedShowMore_KeepsTheRowsAlreadyLoaded_AndRetriesOnlyThatWindow()
    {
        _client.Page = new StudioPage([Item("Потік", TenantStatus.Active)], 120, new Dictionary<TenantStatus, int> { [TenantStatus.Active] = 120 });
        var cut = RenderDirectory();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.sd-more")));

        _client.NextList = StudiosResult<StudioPage>.Fail(StudiosAdminClient.ErrorReadFailed);
        cut.Find("button.sd-more").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Single(cut.FindAll("a.sd-row"));
        var listCallsBeforeRetry = _client.ListCalls;

        _client.NextList = null;
        cut.Find("button.sd-key:not(.sd-more):not([type=submit])").Click();

        cut.WaitForAssertion(() => Assert.Equal(listCallsBeforeRetry + 1, _client.ListCalls));
        Assert.Equal(1, _client.LastSkip);
    }

    [Fact]
    public void AnUnknownStudio_IsNotFound_NotAnEmptyRecord()
    {
        _client.Detail = StudiosResult<StudioDetail?>.Success(null);

        var cut = RenderDetail(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("Studio not found", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("h2.sd-group"));
    }

    [Fact]
    public void AFailedOpeningAudit_ShowsNoDetail()
    {
        _client.Detail = StudiosResult<StudioDetail?>.Fail(StudiosAdminClient.ErrorAuditFailed);

        var cut = RenderDetail(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Empty(cut.FindAll("h2.sd-group"));
    }

    [Fact]
    public void TheDetail_OpensOnce_WithNoRecordedChange_SaysNoneWasRecorded_NotThatNoneHappened()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Deactivated, history: []));

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("No status changes recorded.", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(1, _client.GetCalls);
        Assert.Equal(id, _client.LastStudio);
    }

    [Fact]
    public void TheDetail_ShowsTheStatusHistory_WithTheReason_AndNoAction()
    {
        var id = Guid.NewGuid();
        var change = new StudioStatusChange(
            OperatorAuditActions.TenantsSuspend, Guid.NewGuid(), null, "Repeated charge complaint", DateTimeOffset.UtcNow);
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Suspended, history: [change]));

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("Repeated charge complaint", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("suspended", cut.Find(".sd-hist b").TextContent, StringComparison.Ordinal);
        // Suspend / reactivate / deactivate is #5979; this slice is read-only.
        Assert.Empty(cut.FindAll("button"));
    }

    [Fact]
    public void ThePaymentSection_ListsEachProvider_AsStateOnly_AndReportsNoFailureItCannotKnow()
    {
        var id = Guid.NewGuid();
        var at = new DateTimeOffset(2026, 9, 3, 12, 0, 0, TimeSpan.Zero);
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));
        _client.Payments = StudiosResult<IReadOnlyList<StudioPaymentConnection>>.Success([
            new(PaymentProvider.Monobank, PaymentProviderConnectionStatus.Connected, at, null, null),
            new(PaymentProvider.LiqPay, PaymentProviderConnectionStatus.Disconnected, at, at.AddDays(1), null)]);

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("Monobank", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("LiqPay", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Connected", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Disconnected since", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("no failures recorded", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(1, _client.PaymentCalls);
    }

    [Fact]
    public void AStudioWithNoConnection_SaysThereIsNone()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("No connection.", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void AFailedPaymentLookup_IsNotShownAsNoConnectionOrAsHealthy_AndTheRestOfThePageStays()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));
        _client.Payments = StudiosResult<IReadOnlyList<StudioPaymentConnection>>.Fail(StudiosAdminClient.ErrorReadFailed);

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("Could not fetch the payment connection state", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("No connection.", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("no failures recorded", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("No status changes recorded.", cut.Markup, StringComparison.Ordinal);

        _client.Payments = StudiosResult<IReadOnlyList<StudioPaymentConnection>>.Success([]);
        cut.Find("button.sd-key").Click();
        cut.WaitForAssertion(() => Assert.Contains("No connection.", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(2, _client.PaymentCalls);
        Assert.Equal(1, _client.GetCalls);
    }

    [Fact]
    public void AnUnknownStudio_NeverReadsAPaymentSection()
    {
        _client.Detail = StudiosResult<StudioDetail?>.Success(null);

        var cut = RenderDetail(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("Studio not found", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(0, _client.PaymentCalls);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderDirectory() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<StudiosPage>());

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderDetail(Guid id) =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<StudioDetailPage>(child => child.Add(p => p.StudioId, id)));

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
            "test"))));

    private static StudioListItem Item(string name, TenantStatus status, int owners = 1)
        => new(Guid.NewGuid(), name, name.ToLowerInvariant().Replace(' ', '-'), status, owners, null);

    private static StudioPage Page(params StudioListItem[] items)
        => new(items, items.Length, items.GroupBy(i => i.Status).ToDictionary(g => g.Key, g => g.Count()));

    private static StudioDetail Detail(Guid id, TenantStatus status, IReadOnlyList<StudioStatusChange> history)
        => new(new StudioCore(id, "Дзеркало", "dzerkalo", status), history, new StudioOwners([], 0), null);

    private sealed class Gate(bool allowed) : IPlatformAdminGate
    {
        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask) => Task.FromResult(allowed);
    }

    private sealed class FakeStudiosAdminClient : IStudiosAdminClient
    {
        public StudiosResult<StudioPage>? List { get; set; }

        public StudiosResult<StudioPage>? NextList { get; set; }

        public int LastSkip { get; private set; }

        public StudioPage Page { get; set; } = new([], 0, new Dictionary<TenantStatus, int>());

        public StudiosResult<StudioDetail?> Detail { get; set; } = StudiosResult<StudioDetail?>.Success(null);

        public int ListCalls { get; private set; }

        public int GetCalls { get; private set; }

        public string? LastTerm { get; private set; }

        public Guid LastStudio { get; private set; }

        public Task<StudiosResult<StudioPage>> ListAsync(string? term, int skip, string operatorId, CancellationToken cancellationToken)
        {
            ListCalls++;
            LastTerm = term;
            LastSkip = skip;
            return Task.FromResult(NextList ?? List ?? StudiosResult<StudioPage>.Success(Page));
        }

        public StudiosResult<IReadOnlyList<StudioPaymentConnection>> Payments { get; set; }
            = StudiosResult<IReadOnlyList<StudioPaymentConnection>>.Success([]);

        public int PaymentCalls { get; private set; }

        public Task<StudiosResult<IReadOnlyList<StudioPaymentConnection>>> GetPaymentConnectionsAsync(
            Guid studioId, string operatorId, CancellationToken cancellationToken)
        {
            PaymentCalls++;
            return Task.FromResult(Payments);
        }

        public Task<StudiosResult<StudioDetail?>> GetAsync(Guid studioId, string operatorId, CancellationToken cancellationToken)
        {
            GetCalls++;
            LastStudio = studioId;
            return Task.FromResult(Detail);
        }
    }
}
