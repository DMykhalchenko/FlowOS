using FlowOS.BuildingBlocks.Application.Platform;
using System.Security.Claims;
using FlowOS.Modules.Integrations.Application.PlatformAdmin;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Payments.Application.PlatformAdmin;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Telegram.Application.PlatformAdmin;
using FlowOS.Web.Billing;
using FlowOS.Web.Components.Pages.Platform.Studios;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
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
    private readonly SwitchableGate _gate = new();
    private readonly GraceRoles _roles = new();
    private readonly ISubscriptionAdminClient _subscriptions = Substitute.For<ISubscriptionAdminClient>();

    public StudiosPagesTests()
    {
        Services.AddSingleton<IStudiosAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(_gate);
        Services.AddSingleton<IPlatformRoleGate>(_roles);
        Services.AddSingleton(_subscriptions);
        // ElementReference.FocusAsync — the status sheet focuses its first field on open.
        JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true).SetVoidResult();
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
    public void TheDirectory_IsOneFlatList_WithTheCity_TheTariffGrantedNow_AndTheState()
    {
        _client.Page = Page(
            Item("Дзеркало", TenantStatus.Suspended, city: "Львів", hasPro: true),
            Item("Потік", TenantStatus.Active),
            Item("Рух", TenantStatus.Deactivated, city: "Вінниця"));

        var cut = RenderDirectory();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("a.sd-row").Count));
        Assert.Empty(cut.FindAll("h2.sd-group"));
        var rows = cut.FindAll("a.sd-row").Select(r => r.TextContent).ToList();
        Assert.Contains("Львів", rows[0], StringComparison.Ordinal);
        Assert.Contains("Pro", rows[0], StringComparison.Ordinal);
        Assert.DoesNotContain("no Pro", rows[0], StringComparison.Ordinal);
        Assert.Contains("suspended", rows[0], StringComparison.Ordinal);
        Assert.Contains("—", rows[1], StringComparison.Ordinal);
        Assert.Contains("no Pro", rows[1], StringComparison.Ordinal);
        Assert.Contains("active", rows[1], StringComparison.Ordinal);
        Assert.Contains("closed by owner", rows[2], StringComparison.Ordinal);
    }

    [Fact]
    public void ADirectoryRow_NeverShowsAnOwner()
    {
        _client.Page = Page(Item("Потік", TenantStatus.Active, owners: 2));

        var cut = RenderDirectory();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a.sd-row")));
        var row = cut.Find("a.sd-row");
        Assert.DoesNotContain("@", row.TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("a.sd-row button"));
    }

    [Fact]
    public void TheChips_CountTheWholeSet_AndAChipReadsAgainWithItsFilter_KeepingTheSearchedTerm()
    {
        _client.Page = new StudioPage(
            [Item("Потік", TenantStatus.Active)], 128,
            new Dictionary<TenantStatus, int> { [TenantStatus.Active] = 125, [TenantStatus.Suspended] = 3 }, ProCount: 41);

        var cut = RenderDirectory();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("button.sd-chip").Count));
        var chips = cut.FindAll("button.sd-chip").Select(c => c.TextContent.Trim()).ToList();
        Assert.Equal(["All 128", "Suspended 3", "Pro 41"], chips);
        Assert.Equal(StudioListFilter.All, _client.LastFilter);

        cut.Find("input.sd-fld-in").Input("потік");
        cut.Find("form.sd-fld").Submit();
        cut.WaitForAssertion(() => Assert.Equal("потік", _client.LastTerm));
        cut.FindAll("button.sd-chip")[2].Click();

        cut.WaitForAssertion(() => Assert.Equal(StudioListFilter.Pro, _client.LastFilter));
        Assert.Equal("потік", _client.LastTerm);
        Assert.Equal("true", cut.FindAll("button.sd-chip")[2].GetAttribute("aria-pressed"));
        Assert.Equal("false", cut.FindAll("button.sd-chip")[0].GetAttribute("aria-pressed"));
    }

    // D34-S1 «Активність» — the later of the last booking and the last held class, read for the rows drawn and shown as a day, never as a person.
    private static readonly DateTimeOffset ActivityNow = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheActivityColumn_SaysTodayYesterdayDaysAgoAndTheDate_AndADashWhereThereIsNone()
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(ActivityNow));
        var today = Item("Сьогодні", TenantStatus.Active);
        var yesterday = Item("Вчора", TenantStatus.Active);
        var days = Item("Дні", TenantStatus.Active);
        var date = Item("Дата", TenantStatus.Active);
        var lastYear = Item("Торік", TenantStatus.Active);
        var none = Item("Немає", TenantStatus.Active);
        _client.Page = Page(today, yesterday, days, date, lastYear, none);
        _client.Activity = StudiosResult<IReadOnlyDictionary<Guid, DateTimeOffset>>.Success(new Dictionary<Guid, DateTimeOffset>
        {
            [today.Id] = ActivityNow.AddHours(-1),
            [yesterday.Id] = ActivityNow.AddDays(-1),
            [days.Id] = ActivityNow.AddDays(-3),
            [date.Id] = ActivityNow.AddDays(-20),
            [lastYear.Id] = ActivityNow.AddDays(-400),
        });

        var cut = RenderDirectory();

        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll(".sd-activity").Count));
        var cells = cut.FindAll(".sd-activity").Select(c => c.TextContent.Trim()).ToList();
        Assert.Equal(["today", "yesterday", "3 days ago", "22 Sep", "7 Sep 2025", "—"], cells);
    }

    [Fact]
    public void TheActivityColumn_WhenTheReadFails_DrawsNothingAndSaysSo_NeverADashThatReadsAsNoActivity()
    {
        _client.Page = Page(Item("Потік", TenantStatus.Active));
        _client.Activity = StudiosResult<IReadOnlyDictionary<Guid, DateTimeOffset>>.Fail(StudiosAdminClient.ErrorReadFailed);

        var cut = RenderDirectory();

        cut.WaitForAssertion(() => Assert.Contains("Activity could not be read.", cut.Markup, StringComparison.Ordinal));
        Assert.Single(cut.FindAll("a.sd-row"));
        Assert.All(cut.FindAll(".sd-activity"), c => Assert.Equal(string.Empty, c.TextContent.Trim()));
    }

    [Fact]
    public void TheActivityRead_AsksForTheRowsDrawn_AndShowMoreAsksOnlyForTheNewOnes()
    {
        var first = Item("Перший", TenantStatus.Active);
        var second = Item("Другий", TenantStatus.Active);
        _client.Page = new StudioPage([first], 2, new Dictionary<TenantStatus, int> { [TenantStatus.Active] = 2 });
        var cut = RenderDirectory();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.sd-more")));

        _client.NextList = StudiosResult<StudioPage>.Success(
            new StudioPage([second], 2, new Dictionary<TenantStatus, int> { [TenantStatus.Active] = 2 }));
        cut.Find("button.sd-more").Click();

        cut.WaitForAssertion(() => Assert.Equal(2, _client.ActivityAsked.Count));
        Assert.Equal([first.Id], _client.ActivityAsked[0]);
        Assert.Equal([second.Id], _client.ActivityAsked[1]);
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
    public void TheDetail_ShowsTheStatusHistory_WithTheReason()
    {
        var id = Guid.NewGuid();
        var change = new StudioStatusChange(
            OperatorAuditActions.TenantsSuspend, Guid.NewGuid(), null, "Repeated charge complaint", DateTimeOffset.UtcNow);
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Suspended, history: [change]));

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("Repeated charge complaint", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("suspended", cut.Find(".sd-hist b").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCard_ForASuspendedStudio_ShowsTheStateWithItsDate_AndTheDisplayReason_NeverTheOperatorText()
    {
        var id = Guid.NewGuid();
        var change = new StudioStatusChange(
            OperatorAuditActions.TenantsSuspend, Guid.NewGuid(), null, "Repeated charge complaint", new DateTimeOffset(2026, 10, 10, 9, 0, 0, TimeSpan.Zero));
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Suspended, history: [change]));
        _client.SuspensionReason = StudiosResult<SuspensionDisplayReason>.Success(SuspensionDisplayReason.TariffUnpaid);

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("the tariff payment failed", cut.Find(".sd-card").TextContent, StringComparison.Ordinal));
        var card = cut.Find(".sd-card").TextContent;
        Assert.Contains("Suspended since", card, StringComparison.Ordinal);
        Assert.Contains("October", card, StringComparison.Ordinal);
        Assert.DoesNotContain("Repeated charge complaint", card, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCard_WithNoDisplayReason_ShowsNoReasonLine_AndAnActiveStudioNoDate()
    {
        _client.SuspensionReason = StudiosResult<SuspensionDisplayReason>.Success(SuspensionDisplayReason.NotSpecified);
        var id = Guid.NewGuid();
        var change = new StudioStatusChange(OperatorAuditActions.TenantsActivate, Guid.NewGuid(), null, "ok", new DateTimeOffset(2026, 10, 12, 9, 0, 0, TimeSpan.Zero));
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: [change]));

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sd-card-row")));
        var state = cut.FindAll(".sd-card-row")[0];
        Assert.Equal("Active", state.QuerySelector("b")!.TextContent.Trim());
        Assert.Empty(state.QuerySelectorAll("span"));
    }

    // D52-X40 / DEC-425 — «Написати власнику»: the key is the operator's, the sheet says to whom and from whom, the reason (Audit) and the message are both required,
    // and what goes to the client is the trimmed pair.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> OpenWriteSheet(Guid id, TenantStatus status = TenantStatus.Active)
    {
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, status, history: []));
        var cut = RenderDetail(id);
        cut.WaitForAssertion(() => Assert.Contains("Write to the owner", cut.Markup, StringComparison.Ordinal));
        cut.FindAll(".sd-act").First(e => e.TextContent.Contains("Write to the owner", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sw-in")));
        return cut;
    }

    [Fact]
    public void TheWriteKey_IsOfferedToAnOperator_AlsoOnAClosedStudio_AndNotBelow()
    {
        var id = Guid.NewGuid();
        var closed = OpenWriteSheet(id, TenantStatus.Deactivated);
        Assert.Contains("Write to the owner", closed.Markup, StringComparison.Ordinal);

        _roles.OperatorOrAbove = false;
        var support = RenderDetail(id);
        support.WaitForAssertion(() => Assert.Contains("sd-card", support.Markup));
        Assert.DoesNotContain("Write to the owner", support.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWriteSheet_SaysToWhomAndFromWhom_TheOperatorByFirstNameOnly()
    {
        var cut = OpenWriteSheet(Guid.NewGuid());

        var text = cut.Find(".sw").TextContent;
        Assert.Contains("Дзеркало · owner and administrators", text, StringComparison.Ordinal);
        Assert.Contains("Данило · FlowOS Support", text, StringComparison.Ordinal);
        Assert.Contains("no surname or contacts are shown", text, StringComparison.Ordinal);
        Assert.Contains("required · goes to the Audit", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWriteSheet_WithAnOperatorWhoHasNoFirstName_SaysThePlatformAlone()
    {
        _client.OperatorFirstName = StudiosResult<string?>.Success(null);

        var cut = OpenWriteSheet(Guid.NewGuid());

        Assert.DoesNotContain("· FlowOS Support", cut.Find(".sw").TextContent, StringComparison.Ordinal);
        Assert.Contains("FlowOS Support", cut.Find(".sw").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSendKey_NeedsAReasonOfTenCharactersAndAMessage_AndTheTrimmedPairIsSent()
    {
        var id = Guid.NewGuid();
        var cut = OpenWriteSheet(id);
        Assert.False(cut.Find(".sw-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find(".sw-primary").Click();

        cut.Find("#sw-reason").Input("коротко");
        cut.Find("#sw-text").Input("Привіт");
        Assert.False(cut.Find(".sw-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find(".sw-primary").Click();

        cut.Find("#sw-reason").Input("  Оплата тарифу не пройшла двічі  ");
        cut.Find("#sw-text").Input("  Добрий день!  ");
        Assert.False(cut.Find(".sw-primary").HasAttribute("disabled"));
        cut.Find(".sw-primary").Click();

        cut.WaitForAssertion(() => Assert.Single(_client.Written));
        Assert.Equal((id, "Добрий день!", "Оплата тарифу не пройшла двічі"), _client.Written[0]);
        cut.WaitForAssertion(() => Assert.Contains("The message was sent to the space.", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".sw-in"));
    }

    [Fact]
    public void ARefusedWrite_StaysInTheOpenSheet_WithAnAnswer_AndSendsNothingTwice()
    {
        _client.WriteResult = StudiosResult<Guid>.Fail("conversations.message_empty");
        var cut = OpenWriteSheet(Guid.NewGuid());

        cut.Find("#sw-reason").Input("Оплата тарифу не пройшла двічі");
        cut.Find("#sw-text").Input("Привіт");
        cut.Find(".sw-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("Write the message.", cut.Markup, StringComparison.Ordinal));
        Assert.NotEmpty(cut.FindAll(".sw-in"));
        Assert.DoesNotContain("The message was sent to the space.", cut.Markup, StringComparison.Ordinal);
        Assert.Single(_client.Written);
    }

    [Fact]
    public void NotNow_ClosesTheSheet_AndSendsNothing()
    {
        var cut = OpenWriteSheet(Guid.NewGuid());

        cut.FindAll(".sw-key").First(e => e.TextContent.Contains("Not now", StringComparison.Ordinal)).Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".sw-in")));
        Assert.Empty(_client.Written);
    }

    private StudioDetail DetailWithOwners(Guid id, out Guid firstOwner)
    {
        firstOwner = Guid.NewGuid();
        var owners = new StudioOwners(
            [new StudioOwner(firstOwner, "o•••@example.com", "••• 88 21", AccountKeyShape.Email),
             new StudioOwner(Guid.NewGuid(), "p•••@example.com", null, AccountKeyShape.Email)], 2);
        return Detail(id, TenantStatus.Active, history: []) with { Owners = owners };
    }

    private static string OwnerRow(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
        => cut.FindAll(".sd-card-row").First(r => r.QuerySelector("dt")!.TextContent.Trim() == "Owner").TextContent;

    [Fact]
    public void TheOwnerRow_ShowsTheOwnersName_AskedForTheFirstOwnerOnly_AndTheMaskedPhoneStaysUnderIt()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(DetailWithOwners(id, out var first));
        _client.OwnerName = StudiosResult<string?>.Success("Ostap Hnativ");

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("Ostap Hnativ", OwnerRow(cut), StringComparison.Ordinal));
        Assert.Contains("••• 88 21", OwnerRow(cut), StringComparison.Ordinal);
        Assert.DoesNotContain("o•••@example.com", OwnerRow(cut), StringComparison.Ordinal);
        Assert.Equal([first], _client.OwnerNameAsked);
    }

    [Fact]
    public void TheOwnerRow_WithNoNameOrAFailedRead_KeepsTheMaskedAddress_NeverClaimsThereIsNoName()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(DetailWithOwners(id, out _));

        var none = RenderDetail(id);
        none.WaitForAssertion(() => Assert.Single(_client.OwnerNameAsked));
        none.WaitForAssertion(() => Assert.Contains("o•••@example.com", OwnerRow(none), StringComparison.Ordinal));

        _client.OwnerName = StudiosResult<string?>.Fail(StudiosAdminClient.ErrorReadFailed);
        var failed = RenderDetail(id);
        failed.WaitForAssertion(() => Assert.Equal(2, _client.OwnerNameAsked.Count));
        failed.WaitForAssertion(() => Assert.Contains("o•••@example.com", OwnerRow(failed), StringComparison.Ordinal));
        Assert.Contains("••• 88 21", OwnerRow(failed), StringComparison.Ordinal);
    }

    [Fact]
    public void TheCard_ShowsTheFirstOwnerMasked_TheNumbers_AndNeverAFullAddress()
    {
        var id = Guid.NewGuid();
        var owners = new StudioOwners(
            [new StudioOwner(Guid.NewGuid(), "o•••@example.com", "••• 88 21", AccountKeyShape.Email),
             new StudioOwner(Guid.NewGuid(), "p•••@example.com", null, AccountKeyShape.Email)], 2);
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []) with { Owners = owners });
        _client.Students = StudiosResult<int>.Success(214);
        _client.WeekBookings = StudiosResult<int>.Success(18);

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("214", cut.Find(".sd-card").TextContent, StringComparison.Ordinal));
        var card = cut.Find(".sd-card").TextContent;
        Assert.Contains("o•••@example.com", card, StringComparison.Ordinal);
        Assert.Contains("phone ••• 88 21", card, StringComparison.Ordinal);
        Assert.Contains("and 1 more", card, StringComparison.Ordinal);
        Assert.Contains("bookings: 18", card, StringComparison.Ordinal);
        Assert.DoesNotContain("p•••", card, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCard_WhenANumberCannotBeRead_SaysSo_NotZero()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));
        _client.Students = StudiosResult<int>.Fail(StudiosAdminClient.ErrorReadFailed);
        _client.WeekBookings = StudiosResult<int>.Success(7);

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("Could not be read", cut.Find(".sd-card").TextContent, StringComparison.Ordinal));
        var card = cut.Find(".sd-card").TextContent;
        Assert.Contains("bookings: 7", card, StringComparison.Ordinal);
        Assert.DoesNotContain("Students0", card.Replace(" ", string.Empty), StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll("button.sd-key"));
    }

    [Fact]
    public void TheLimitsRow_WithoutPro_SaysTheLimitAndTheUseInOneLine_AndFlagsAnOverLimitHall()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));
        _client.Limits = StudiosResult<StudioLimits>.Success(new StudioLimits(3, 2, 5, 4));

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("halls for rent 2 of 3 · online 4 of 5 a week", cut.Find(".sd-card").TextContent, StringComparison.Ordinal));
        Assert.DoesNotContain("over the limit", cut.Find(".sd-card").TextContent, StringComparison.Ordinal);

        _client.Limits = StudiosResult<StudioLimits>.Success(new StudioLimits(1, 2, 5, 4));
        var over = RenderDetail(id);
        over.WaitForAssertion(() => Assert.Contains("halls for rent 2 of 1 · online 4 of 5 a week · over the limit", over.Find(".sd-card").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void TheLimitsRow_WithPro_SaysNoLimit_AndShowsTheUseUnderIt()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));
        _client.Limits = StudiosResult<StudioLimits>.Success(new StudioLimits(null, 2, null, 4));

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("no limit", cut.Find(".sd-card").TextContent, StringComparison.Ordinal));
        Assert.Contains("halls for rent 2 · online 4 a week", cut.Find(".sd-card").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLimitsRow_WhenItCannotBeRead_SaysSo_NeverNoLimit_AndOffersARetry()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));
        _client.Limits = StudiosResult<StudioLimits>.Fail(StudiosAdminClient.ErrorReadFailed);

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("Could not be read", cut.Find(".sd-card").TextContent, StringComparison.Ordinal));
        Assert.DoesNotContain("no limit", cut.Find(".sd-card").TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll("button.sd-key"));
    }

    [Fact]
    public void AnActiveStudio_OffersSuspendAndDeactivate_NeverReactivate()
    {
        var cut = OpenDetail(TenantStatus.Active);

        Assert.Equal(["Suspend", "Deactivate", "Write to the owner"], cut.FindAll("button.sd-act").Select(b => b.TextContent.Trim()));
    }

    [Fact]
    public void ASuspendedStudio_OffersReactivateAndDeactivate_NeverSuspend()
    {
        var cut = OpenDetail(TenantStatus.Suspended);

        Assert.Equal(["Reactivate", "Deactivate", "Write to the owner"], cut.FindAll("button.sd-act").Select(b => b.TextContent.Trim()));
    }

    [Fact]
    public void ADeactivatedStudio_OffersNoAction_AndSaysWhy()
    {
        var cut = OpenDetail(TenantStatus.Deactivated);

        // No status action is left; the one key a closed studio still has is the message to its owners (DEC-425).
        Assert.Equal(["Write to the owner"], cut.FindAll("button.sd-act").Select(b => b.TextContent.Trim()));
        Assert.Contains("Deactivation is final", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Suspend_NeedsAReasonOfTheMinimumLength_BeforeItCanBeConfirmed()
    {
        var cut = OpenDetail(TenantStatus.Active);
        cut.Find("button.sd-act").Click();

        Assert.False(cut.Find("button.ss-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find("button.ss-primary").Click();

        cut.Find("#ss-reason").Input("too short");
        Assert.False(cut.Find("button.ss-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find("button.ss-primary").Click();
        Assert.Contains("at least 10 characters", cut.Markup, StringComparison.Ordinal);

        cut.Find("#ss-reason").Input("Repeated charge complaint");
        Assert.False(cut.Find("button.ss-primary").HasAttribute("disabled"));
    }

    [Fact]
    public void Suspend_SendsTheTrimmedReason_UpdatesTheStatus_AndAddsTheHistoryLine()
    {
        var cut = OpenDetail(TenantStatus.Active);
        _client.Change = StudiosResult<TenantStatusChangeResult>.Success(new(TenantStatus.Suspended, Changed: true));

        cut.Find("button.sd-act").Click();
        cut.Find("#ss-reason").Input("  Repeated charge complaint  ");
        cut.Find("button.ss-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("Studio suspended.", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(StudioStatusAction.Suspend, _client.LastAction);
        Assert.Equal("Repeated charge complaint", _client.LastReason);
        Assert.Empty(cut.FindAll("[role=dialog]"));
        Assert.Contains("Reactivate", cut.FindAll("button.sd-act").Select(b => b.TextContent.Trim()));
        Assert.Contains("Repeated charge complaint", cut.Find(".sd-hist .sd-why").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Reactivate_NeedsAReason_BeforeItCanBeConfirmed_AndSendsItTrimmed()
    {
        var cut = OpenDetail(TenantStatus.Suspended);
        _client.Change = StudiosResult<TenantStatusChangeResult>.Success(new(TenantStatus.Active, Changed: true));

        cut.FindAll("button.sd-act").First(b => b.TextContent.Trim() == "Reactivate").Click();

        Assert.NotEmpty(cut.FindAll("#ss-reason"));
        Assert.False(cut.Find("button.ss-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find("button.ss-primary").Click();
        cut.Find("#ss-reason").Input("too short");
        Assert.False(cut.Find("button.ss-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find("button.ss-primary").Click();
        cut.Find("#ss-reason").Input("  Paid by transfer, checked  ");
        cut.Find("button.ss-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("Studio reactivated.", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(StudioStatusAction.Activate, _client.LastAction);
        Assert.Equal("Paid by transfer, checked", _client.LastReason);
    }

    [Fact]
    public void Deactivate_AlsoNeedsTheStudiosNameTyped_CaseInsensitively()
    {
        var cut = OpenDetail(TenantStatus.Active);
        cut.FindAll("button.sd-act").First(b => b.TextContent.Trim() == "Deactivate").Click();
        cut.Find("#ss-reason").Input("Owner closed the studio, confirmed by email");

        Assert.False(cut.Find("button.ss-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find("button.ss-primary").Click();

        cut.Find("#ss-name").Input("wrong name");
        Assert.False(cut.Find("button.ss-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find("button.ss-primary").Click();

        cut.Find("#ss-name").Input("  дзеркало ");
        Assert.False(cut.Find("button.ss-primary").HasAttribute("disabled"));
    }

    [Fact]
    public void ARepeatByASecondOperator_SaysNoChange_AndAddsNoHistoryLine()
    {
        var cut = OpenDetail(TenantStatus.Active);
        _client.Change = StudiosResult<TenantStatusChangeResult>.Success(new(TenantStatus.Suspended, Changed: false));

        cut.Find("button.sd-act").Click();
        cut.Find("#ss-reason").Input("Repeated charge complaint");
        cut.Find("button.ss-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("already suspended — no change", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Studio suspended.", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".sd-hist"));
    }

    [Fact]
    public void ALostPlatformAdminRole_WritesNothing_AtTheMomentOfTheClick()
    {
        var cut = OpenDetail(TenantStatus.Active);
        cut.Find("button.sd-act").Click();
        cut.Find("#ss-reason").Input("Repeated charge complaint");

        _gate.Allowed = false;
        cut.Find("button.ss-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("sd-state", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(0, _client.ChangeCalls);
        Assert.Empty(cut.FindAll("[role=dialog]"));
    }

    [Fact]
    public void AWriteThatFails_WithTheStatusUnchanged_KeepsTheSheetOpen_AndSaysNothingChanged()
    {
        var cut = OpenDetail(TenantStatus.Active);
        _client.Change = StudiosResult<TenantStatusChangeResult>.Fail(StudiosAdminClient.ErrorWriteFailed);
        _client.Status = StudiosResult<TenantStatus?>.Success(TenantStatus.Active);

        cut.Find("button.sd-act").Click();
        cut.Find("#ss-reason").Input("Repeated charge complaint");
        cut.Find("button.ss-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("Nothing was changed", cut.Markup, StringComparison.Ordinal));
        Assert.NotEmpty(cut.FindAll("[role=dialog]"));
        Assert.Equal("Repeated charge complaint", cut.Find("#ss-reason").GetAttribute("value"));
    }

    [Fact]
    public void AWriteThatFails_WhenTheStatusCannotBeReadBack_DoesNotClaimNothingChanged()
    {
        var cut = OpenDetail(TenantStatus.Active);
        _client.Change = StudiosResult<TenantStatusChangeResult>.Fail(StudiosAdminClient.ErrorWriteFailed);
        _client.Status = StudiosResult<TenantStatus?>.Fail(StudiosAdminClient.ErrorReadFailed);

        cut.Find("button.sd-act").Click();
        cut.Find("#ss-reason").Input("Repeated charge complaint");
        cut.Find("button.ss-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("could not be checked", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Nothing was changed", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void AWriteThatFails_ButLanded_ReportsTheStatusItReadBack()
    {
        var cut = OpenDetail(TenantStatus.Active);
        _client.Change = StudiosResult<TenantStatusChangeResult>.Fail(StudiosAdminClient.ErrorWriteFailed);
        _client.Status = StudiosResult<TenantStatus?>.Success(TenantStatus.Suspended);

        cut.Find("button.sd-act").Click();
        cut.Find("#ss-reason").Input("Repeated charge complaint");
        cut.Find("button.ss-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("Studio suspended.", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("[role=dialog]"));
    }

    [Fact]
    public void ADeactivatedStudioSeenLate_ShowsTheTerminalState_NotAnError()
    {
        var cut = OpenDetail(TenantStatus.Suspended);
        _client.Change = StudiosResult<TenantStatusChangeResult>.Fail("tenant.already_deactivated");

        cut.FindAll("button.sd-act").First(b => b.TextContent.Trim() == "Reactivate").Click();
        cut.Find("#ss-reason").Input("Repeated charge complaint");
        cut.Find("button.ss-primary").Click();

        cut.WaitForAssertion(() => Assert.Equal(["Write to the owner"], cut.FindAll("button.sd-act").Select(b => b.TextContent.Trim())));
        Assert.Contains("Deactivation is final", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhileAWriteIsInFlight_TheSheetCannotBeDismissed_AndNothingIsEditable()
    {
        var cut = OpenDetail(TenantStatus.Active);
        var gate = new TaskCompletionSource<StudiosResult<TenantStatusChangeResult>>();
        _client.PendingChange = gate.Task;

        cut.Find("button.sd-act").Click();
        cut.Find("#ss-reason").Input("Repeated charge complaint");
        cut.Find("button.ss-primary").Click();

        cut.WaitForAssertion(() => Assert.True(cut.Find("#ss-reason").HasAttribute("disabled")));
        // The scrim (and Esc, a swipe) all land on DismissAsync, which refuses mid-write.
        cut.Find(".fsh-scrim").Click();
        Assert.NotEmpty(cut.FindAll("[role=dialog]"));
        Assert.True(cut.Find("button.ss-primary").HasAttribute("disabled"));

        gate.SetResult(StudiosResult<TenantStatusChangeResult>.Success(new(TenantStatus.Suspended, Changed: true)));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role=dialog]")));
    }

    [Fact]
    public void WhileTheSheetIsOpen_ThePageBehindItIsInert_AndClickingTheScrimDismissesIt()
    {
        var cut = OpenDetail(TenantStatus.Active);
        Assert.False(cut.Find("section.sd").HasAttribute("inert"));

        cut.Find("button.sd-act").Click();
        Assert.True(cut.Find("section.sd").HasAttribute("inert"));

        cut.Find(".fsh-scrim").Click();

        Assert.Empty(cut.FindAll("[role=dialog]"));
        Assert.False(cut.Find("section.sd").HasAttribute("inert"));
        Assert.Equal(0, _client.ChangeCalls);
    }

    [Fact]
    public async Task Cancelling_ClosesTheSheet_AndWritesNothing()
    {
        var cut = OpenDetail(TenantStatus.Active);
        cut.Find("button.sd-act").Click();

        // §4d (#6831): no Cancel key in the body — a tap outside the sheet is the exit.
        Assert.Empty(cut.FindAll("button.ss-key:not(.ss-primary)"));
        cut.Find(".fsh-scrim").Click();

        Assert.Empty(cut.FindAll("[role=dialog]"));
        Assert.Equal(0, _client.ChangeCalls);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> OpenDetail(TenantStatus status)
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, status, history: []));
        var cut = RenderDetail(id);
        cut.WaitForAssertion(() => Assert.Contains("h2", cut.Markup, StringComparison.Ordinal));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("h2.sd-group")));
        return cut;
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

    [Fact]
    public void TheIntegrationsSection_ListsEachIntegration_WithConnectedState_AndTheLastRecordedFailureOrNone()
    {
        var id = Guid.NewGuid();
        var at = new DateTimeOffset(2026, 9, 3, 12, 0, 0, TimeSpan.Zero);
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));
        _client.Integrations = StudiosResult<IReadOnlyList<StudioIntegration>>.Success([
            new(ExternalProvider.Google, ExternalCapability.CalendarSync, true, at, at.AddDays(2)),
            new(ExternalProvider.Meta, ExternalCapability.Messaging, false, null, null)]);

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("Google · Calendar sync", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("Meta · Messaging", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Not connected", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("last failure 5 Sep", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("no failures recorded", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(1, _client.IntegrationCalls);
    }

    [Fact]
    public void AStudioWithNoIntegration_SaysThereIsNone()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("No integrations.", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void AFailedIntegrationsLookup_IsNotShownAsNoneOrAsHealthy_AndTheOtherSectionsStay()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));
        _client.Integrations = StudiosResult<IReadOnlyList<StudioIntegration>>.Fail(StudiosAdminClient.ErrorReadFailed);

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("Could not fetch the integrations", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("No integrations.", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("no failures recorded", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("No connection.", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("No status changes recorded.", cut.Markup, StringComparison.Ordinal);

        _client.Integrations = StudiosResult<IReadOnlyList<StudioIntegration>>.Success([]);
        cut.Find("button.sd-key").Click();
        cut.WaitForAssertion(() => Assert.Contains("No integrations.", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(2, _client.IntegrationCalls);
        Assert.Equal(1, _client.GetCalls);
    }

    [Fact]
    public void AnUnknownStudio_NeverReadsAnIntegrationsSection()
    {
        _client.Detail = StudiosResult<StudioDetail?>.Success(null);

        var cut = RenderDetail(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("Studio not found", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(0, _client.IntegrationCalls);
    }

    [Fact]
    public void TheTelegramSection_ForAnEnabledBot_SaysEnabled_AndReportsNoFailureItCannotKnow()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));
        _client.Telegram = StudiosResult<StudioTelegramBot?>.Success(
            new StudioTelegramBot(true, new DateTimeOffset(2026, 9, 3, 12, 0, 0, TimeSpan.Zero), null));

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("Studio bot", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("Enabled", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("no failures recorded", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(1, _client.TelegramCalls);
    }

    [Fact]
    public void TheTelegramSection_ForADisabledBot_SaysSinceWhen()
    {
        var id = Guid.NewGuid();
        var at = new DateTimeOffset(2026, 9, 3, 12, 0, 0, TimeSpan.Zero);
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));
        _client.Telegram = StudiosResult<StudioTelegramBot?>.Success(new StudioTelegramBot(false, at, at.AddDays(2)));

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("Disabled since 5 Sep", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void AStudioWithNoBot_SaysNoneIsConfigured()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("No bot configured.", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("no failures recorded", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedTelegramLookup_IsNotShownAsNoBotOrAsHealthy_AndTheOtherSectionsStay()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(Detail(id, TenantStatus.Active, history: []));
        _client.Telegram = StudiosResult<StudioTelegramBot?>.Fail(StudiosAdminClient.ErrorReadFailed);

        var cut = RenderDetail(id);

        cut.WaitForAssertion(() => Assert.Contains("Could not fetch the Telegram bot state", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("No bot configured.", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("no failures recorded", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("No connection.", cut.Markup, StringComparison.Ordinal);

        _client.Telegram = StudiosResult<StudioTelegramBot?>.Success(null);
        cut.Find("button.sd-key").Click();
        cut.WaitForAssertion(() => Assert.Contains("No bot configured.", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(2, _client.TelegramCalls);
        Assert.Equal(1, _client.GetCalls);
    }

    [Fact]
    public void AnUnknownStudio_NeverReadsATelegramSection()
    {
        _client.Detail = StudiosResult<StudioDetail?>.Success(null);

        var cut = RenderDetail(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("Studio not found", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(0, _client.TelegramCalls);
    }

    [Fact]
    public void TheGraceKey_IsOfferedOnlyWhenTheAggregateWouldAcceptIt_AndOnlyFromOperator()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(DetailWithGrace(id, graceOffered: false));
        var withoutGrace = RenderDetail(id);
        withoutGrace.WaitForAssertion(() => Assert.Contains("sd-card", withoutGrace.Markup));
        Assert.DoesNotContain("+7 days", withoutGrace.Markup, StringComparison.Ordinal);

        _client.Detail = StudiosResult<StudioDetail?>.Success(DetailWithGrace(id, graceOffered: true));
        var offered = RenderDetail(id);
        offered.WaitForAssertion(() => Assert.Contains("+7 days", offered.Markup, StringComparison.Ordinal));

        _roles.OperatorOrAbove = false;
        var support = RenderDetail(id);
        support.WaitForAssertion(() => Assert.Contains("sd-card", support.Markup));
        Assert.DoesNotContain("+7 days", support.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGrace_Confirmed_CallsTheSubscriptionCommandForTheStudio_AndTheKeyIsGoneAfterIt()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(DetailWithGrace(id, graceOffered: true));
        _subscriptions.GrantGraceAsync(Arg.Any<SubscriptionSubjectKind>(), Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<string>(), Arg.Any<OperatorContext>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubscriptionActionResult(true, null)));
        var cut = RenderDetail(id);
        cut.WaitForAssertion(() => Assert.Contains("+7 days", cut.Markup, StringComparison.Ordinal));

        cut.FindAll(".sd-act").First(e => e.TextContent.Contains("+7 days", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sas-in")));
        cut.FindAll(".sas-in")[0].Input("5");
        cut.FindAll(".sas-in")[1].Input("The bank confirmed the transfer is on its way");
        cut.Find(".sas-primary").Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("+7 days", cut.Markup, StringComparison.Ordinal));
        _subscriptions.Received(1).GrantGraceAsync(
            SubscriptionSubjectKind.Studio, id, 5, "The bank confirmed the transfer is on its way", Arg.Any<OperatorContext>(), Arg.Any<CancellationToken>());
        Assert.Contains("Grace period given.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGrace_Refused_StaysInTheOpenSheet_AndTheKeyStays()
    {
        var id = Guid.NewGuid();
        _client.Detail = StudiosResult<StudioDetail?>.Success(DetailWithGrace(id, graceOffered: true));
        _subscriptions.GrantGraceAsync(Arg.Any<SubscriptionSubjectKind>(), Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<string>(), Arg.Any<OperatorContext>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubscriptionActionResult(false, "platform.subscription.grace_already_granted")));
        var cut = RenderDetail(id);
        cut.WaitForAssertion(() => Assert.Contains("+7 days", cut.Markup, StringComparison.Ordinal));

        cut.FindAll(".sd-act").First(e => e.TextContent.Contains("+7 days", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sas-in")));
        cut.FindAll(".sas-in")[0].Input("3");
        cut.FindAll(".sas-in")[1].Input("A second request in the same case");
        cut.Find(".sas-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("already", cut.Markup, StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(cut.FindAll(".sas-in"));
        Assert.DoesNotContain("Grace period given.", cut.Markup, StringComparison.Ordinal);
    }

    private static StudioDetail DetailWithGrace(Guid id, bool graceOffered)
        => new(new StudioCore(id, "Дзеркало", "dzerkalo", TenantStatus.Active), [], new StudioOwners([], 0),
            new StudioSubscriptionSummary(SubscriptionPlan.Pro, SubscriptionStatus.PastDue, new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero), false, graceOffered));

    private sealed class GraceRoles : IPlatformRoleGate
    {
        public bool OperatorOrAbove { get; set; } = true;

        public Task<bool> IsAtLeastSupportAsync(ClaimsPrincipal user) => Task.FromResult(true);
        public Task<bool> IsAtLeastOperatorAsync(ClaimsPrincipal user) => Task.FromResult(OperatorOrAbove);
        public Task<bool> IsAtLeastAdminAsync(ClaimsPrincipal user) => Task.FromResult(false);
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

    private static StudioListItem Item(string name, TenantStatus status, int owners = 1, string? city = null, bool hasPro = false)
        => new(Guid.NewGuid(), name, name.ToLowerInvariant().Replace(' ', '-'), status, owners, null, city, hasPro);

    private static StudioPage Page(params StudioListItem[] items)
        => new(items, items.Length, items.GroupBy(i => i.Status).ToDictionary(g => g.Key, g => g.Count()));

    private static StudioDetail Detail(Guid id, TenantStatus status, IReadOnlyList<StudioStatusChange> history)
        => new(new StudioCore(id, "Дзеркало", "dzerkalo", status), history, new StudioOwners([], 0), null);

    private sealed class SwitchableGate : IPlatformAdminGate
    {
        public bool Allowed { get; set; } = true;

        public Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask) => IsPlatformAdminAsync(authenticationStateTask);

        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask) => Task.FromResult(Allowed);
    }

    private sealed class Gate(bool allowed) : IPlatformAdminGate
    {
        public Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask) => IsPlatformAdminAsync(authenticationStateTask);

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

        public StudioListFilter LastFilter { get; private set; }

        public Task<StudiosResult<StudioPage>> ListAsync(
            string? term, int skip, string operatorId, CancellationToken cancellationToken, StudioListFilter filter = StudioListFilter.All)
        {
            ListCalls++;
            LastFilter = filter;
            LastTerm = term;
            LastSkip = skip;
            return Task.FromResult(NextList ?? List ?? StudiosResult<StudioPage>.Success(Page));
        }

        public StudiosResult<TenantStatusChangeResult> Change { get; set; } =
            StudiosResult<TenantStatusChangeResult>.Success(new(TenantStatus.Active, Changed: true));

        public Task<StudiosResult<TenantStatusChangeResult>>? PendingChange { get; set; }

        public StudiosResult<TenantStatus?> Status { get; set; } = StudiosResult<TenantStatus?>.Success(null);

        public int ChangeCalls { get; private set; }

        public StudioStatusAction? LastAction { get; private set; }

        public string? LastReason { get; private set; }

        public Task<StudiosResult<TenantStatusChangeResult>> ChangeStatusAsync(
            Guid studioId, StudioStatusAction action, string? reason, string operatorId, CancellationToken cancellationToken)
        {
            ChangeCalls++;
            LastAction = action;
            LastReason = reason;
            return PendingChange ?? Task.FromResult(Change);
        }

        public Task<StudiosResult<TenantStatus?>> GetStatusAsync(Guid studioId, CancellationToken cancellationToken)
            => Task.FromResult(Status);

        public StudiosResult<IReadOnlyList<StudioPaymentConnection>> Payments { get; set; }
            = StudiosResult<IReadOnlyList<StudioPaymentConnection>>.Success([]);

        public int PaymentCalls { get; private set; }

        public StudiosResult<IReadOnlyList<StudioIntegration>> Integrations { get; set; }
            = StudiosResult<IReadOnlyList<StudioIntegration>>.Success([]);

        public int IntegrationCalls { get; private set; }

        public Task<StudiosResult<IReadOnlyList<StudioIntegration>>> GetIntegrationsAsync(
            Guid studioId, string operatorId, CancellationToken cancellationToken)
        {
            IntegrationCalls++;
            return Task.FromResult(Integrations);
        }

        public StudiosResult<StudioTelegramBot?> Telegram { get; set; } = StudiosResult<StudioTelegramBot?>.Success(null);

        public int TelegramCalls { get; private set; }

        public Task<StudiosResult<StudioTelegramBot?>> GetTelegramBotAsync(
            Guid studioId, string operatorId, CancellationToken cancellationToken)
        {
            TelegramCalls++;
            return Task.FromResult(Telegram);
        }

        public StudiosResult<int> Students { get; set; } = StudiosResult<int>.Success(0);

        public StudiosResult<int> WeekBookings { get; set; } = StudiosResult<int>.Success(0);

        public StudiosResult<SuspensionDisplayReason> SuspensionReason { get; set; } =
            StudiosResult<SuspensionDisplayReason>.Success(SuspensionDisplayReason.NotSpecified);

        public StudiosResult<StudioLimits> Limits { get; set; } = StudiosResult<StudioLimits>.Success(new StudioLimits(null, 0, null, 0));

        public Task<StudiosResult<StudioLimits>> GetLimitsAsync(Guid studioId, string operatorId, CancellationToken cancellationToken)
            => Task.FromResult(Limits);

        public StudiosResult<Guid> WriteResult { get; set; } = StudiosResult<Guid>.Success(Guid.NewGuid());

        public List<(Guid StudioId, string? Text, string? Reason)> Written { get; } = [];

        public Task<StudiosResult<Guid>> WriteToOwnerAsync(Guid studioId, string? text, string? reason, string operatorId, CancellationToken cancellationToken)
        {
            Written.Add((studioId, text, reason));
            return Task.FromResult(WriteResult);
        }

        public StudiosResult<string?> OperatorFirstName { get; set; } = StudiosResult<string?>.Success("Данило");

        public Task<StudiosResult<string?>> GetOperatorFirstNameAsync(string operatorId, CancellationToken cancellationToken) => Task.FromResult(OperatorFirstName);

        public StudiosResult<string?> OwnerName { get; set; } = StudiosResult<string?>.Success(null);

        public List<Guid> OwnerNameAsked { get; } = [];

        public Task<StudiosResult<string?>> GetOwnerNameAsync(Guid studioId, Guid ownerAccountId, string operatorId, CancellationToken cancellationToken)
        {
            OwnerNameAsked.Add(ownerAccountId);
            return Task.FromResult(OwnerName);
        }

        public StudiosResult<IReadOnlyDictionary<Guid, DateTimeOffset>> Activity { get; set; } =
            StudiosResult<IReadOnlyDictionary<Guid, DateTimeOffset>>.Success(new Dictionary<Guid, DateTimeOffset>());

        public List<IReadOnlyCollection<Guid>> ActivityAsked { get; } = [];

        public Task<StudiosResult<IReadOnlyDictionary<Guid, DateTimeOffset>>> GetActivityAsync(
            IReadOnlyCollection<Guid> studioIds, string operatorId, CancellationToken cancellationToken)
        {
            ActivityAsked.Add(studioIds);
            return Task.FromResult(Activity);
        }

        public Task<StudiosResult<int>> GetStudentCountAsync(Guid studioId, string operatorId, CancellationToken cancellationToken)
            => Task.FromResult(Students);

        public Task<StudiosResult<int>> GetWeekBookingsAsync(Guid studioId, string operatorId, CancellationToken cancellationToken)
            => Task.FromResult(WeekBookings);

        public Task<StudiosResult<SuspensionDisplayReason>> GetSuspensionReasonAsync(Guid studioId, CancellationToken cancellationToken)
            => Task.FromResult(SuspensionReason);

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
