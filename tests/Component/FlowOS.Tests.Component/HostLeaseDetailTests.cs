using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4646 — HostLeaseDetail: the LANDLORD's sheet. «Відкликати» retracts an unanswered offer on one tap
// (HostLease.Withdraw takes only the clock); «Завершити» gates on a required reason, which the domain
// itself refuses blank (host_lease.reason_code_required). Accept/Decline are absent by design — only the
// grantee answers (DEC-032/DEC-098).
public sealed class HostLeaseDetailTests : FlowOSTestContext
{
    private static readonly Guid TenantGuid = Guid.NewGuid();

    [Fact]
    public void RendersScopeContext_AndGranteeFocus()
    {
        var cut = RenderDetail(new FakeHostLeaseClient());

        Assert.Equal("Great hall", cut.Find(".hld-hero-ctx").TextContent.Trim());
        Assert.Equal("Марта Дорошенко", cut.Find(".hld-hero-title").TextContent.Trim());
    }

    [Fact]
    public void Proposed_OffersWithdrawOnly_NeverAcceptOrEnd()
    {
        var cut = RenderDetail(new FakeHostLeaseClient());
        var dock = Services.GetRequiredService<ShellDockState>();

        var keys = dock.Current!.Keys!;
        Assert.Contains(keys, k => k.IconName == "back-arrow");
        var action = Assert.Single(keys, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("Withdraw", action.Label);
        Assert.True(action.Enabled);
        _ = cut;
    }

    [Fact]
    public async Task WithdrawKey_OnSuccess_CallsWithdraw_AndRaisesOnResolvedWithTheReadBackRow()
    {
        HostLeaseDto? resolved = null;
        var client = new FakeHostLeaseClient();
        var cut = RenderDetail(client, onResolved: l => resolved = l);

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.True(client.WithdrawCalled);
        Assert.Equal(TenantGuid, client.LastTenantId?.Value);
        // The state the store reports, never one the sheet inferred from "the call did not throw".
        Assert.Equal("Withdrawn", resolved?.Status);
    }

    [Fact]
    public void Active_OffersEnd_WhichOpensTheReasonFieldRatherThanActing()
    {
        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Active"));
        var dock = Services.GetRequiredService<ShellDockState>();

        var end = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("End", end.Label);
        Assert.Empty(cut.FindAll(".hld-field"));
    }

    [Fact]
    public async Task EndKey_OpensReasonField_AndStaysDisabledUntilNonBlank()
    {
        var client = new FakeHostLeaseClient();
        var cut = RenderDetail(client, Item("Active"));
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        // The domain refuses a blank reason (host_lease.reason_code_required), so the key waits on its
        // own argument rather than being offered and then refused.
        Assert.Single(cut.FindAll(".hld-field"));
        Assert.False(Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).Enabled);
        Assert.False(client.EndCalled);

        cut.Find(".hld-input").Input("зал на ремонті");

        var confirm = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        Assert.True(confirm.Enabled);
        await cut.InvokeAsync(() => confirm.OnClick.InvokeAsync());

        Assert.Equal("зал на ремонті", client.LastReasonCode);
    }

    [Theory]
    [InlineData("Declined")]
    [InlineData("Withdrawn")]
    [InlineData("Ended")]
    public void Terminal_OffersOnlyTheExitKey(string status)
    {
        var cut = RenderDetail(new FakeHostLeaseClient(), Item(status));
        var dock = Services.GetRequiredService<ShellDockState>();

        var key = Assert.Single(dock.Current!.Keys!);
        Assert.Equal("back-arrow", key.IconName);
    }

    [Fact]
    public async Task RefusedTransition_ShowsTheDomainReason_AndReEnablesTheDock()
    {
        var client = new FakeHostLeaseClient(refusal: "host_lease.not_proposed");
        var cut = RenderDetail(client);
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        Assert.Single(cut.FindAll(".flow-inline-message-error"));
        Assert.True(Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).Enabled);
    }

    [Fact]
    public void FreeLease_ReadsAsFree_NotAsZeroMoney()
    {
        using var culture = UiCultureScope.Use("uk");
        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Proposed", rateKopecks: 0));

        Assert.Contains("безкоштовно", cut.Markup);
        Assert.DoesNotContain("0.00 UAH", cut.Markup);
    }

    // ---- #6315 — the record rows, the rate's unit, and the «use» block ------------------------------

    // The owner's screenshot: a lease for 07.09–14.09 (Kyiv), accepted 07.09, opened after it lapsed. The
    // state row read «Строк минув · 07.09.2026» — the ACCEPTANCE date under a window running to 14.09.
    [Fact]
    public void ExpiredActive_StateRowCarriesTheWindowsLastDay_NotTheAcceptanceDate()
    {
        using var culture = UiCultureScope.Use("uk");
        var lease = KyivWindowLease(accepted: true);

        var cut = RenderDetail(new FakeHostLeaseClient(), lease, nowUtc: lease.EffectiveToUtc.AddDays(3));

        var expired = RowRight(cut, "Строк минув");
        Assert.Equal("14 вересня", expired);
        Assert.Equal("7 вер. — 14 вер. · строк минув", cut.Find(".hld-hero-sub").TextContent.Trim());
        Assert.Equal("7 вересня", RowRight(cut, "Прийнято"));
    }

    // The spec keeps «Завершити» on an expired-but-Active lease: the domain still permits ending it, and
    // ending is what records WHY. Pinned so the key is not "fixed" away as a bug.
    [Fact]
    public void ExpiredActive_KeepsTheEndKey()
    {
        var lease = KyivWindowLease(accepted: true);
        RenderDetail(new FakeHostLeaseClient(), lease, nowUtc: lease.EffectiveToUtc.AddDays(3));

        var end = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("End", end.Label);
    }

    // Exactly AT EffectiveToUtc the lease is expired — the same exclusive boundary as HostLease.AuthorisesAt.
    [Fact]
    public void ActiveAtItsLastLiveSecond_IsNotExpired_AndAtTheBoundaryIs()
    {
        using var culture = UiCultureScope.Use("uk");
        var lease = KyivWindowLease(accepted: true);

        var live = RenderDetail(new FakeHostLeaseClient(), lease, nowUtc: lease.EffectiveToUtc.AddSeconds(-1));
        Assert.Null(RowRight(live, "Строк минув"));

        var lapsed = Render<HostLeaseDetail>(p => p
            .Add(c => c.Lease, lease)
            .Add(c => c.NowUtc, lease.EffectiveToUtc)
            .Add(c => c.StudioTenantId, TenantGuid));
        Assert.NotNull(RowRight(lapsed, "Строк минув"));
    }

    // A window stored as Kyiv midnight is 21:00Z the day before; `.LocalDateTime` on a UTC host rendered it
    // a day early. The hero now reads the studio's clock.
    [Fact]
    public void HeroWindow_IsOnTheStudioClock()
    {
        using var culture = UiCultureScope.Use("uk");
        var lease = KyivWindowLease(accepted: true);
        var cut = RenderDetail(new FakeHostLeaseClient(), lease, nowUtc: lease.EffectiveFromUtc.AddHours(1));

        Assert.Equal("7 вер. — 14 вер. · діє", cut.Find(".hld-hero-sub").TextContent.Trim());
    }

    [Fact]
    public void Rate_CarriesItsUnit()
    {
        using var culture = UiCultureScope.Use("uk");
        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Active"));

        Assert.Contains("за заняття", RowRight(cut, "Ставка"));
    }

    [Fact]
    public void Ended_RecordsTheEndDayAndItsReason_AsOneRow()
    {
        using var culture = UiCultureScope.Use("uk");
        var lease = Item("Ended") with { AcceptedAt = DateTimeOffset.UtcNow.AddDays(-5), EndReasonCode = "зал на ремонті" };

        var cut = RenderDetail(new FakeHostLeaseClient(), lease);

        var row = Assert.Single(cut.FindAll(".hld-row"), r => r.TextContent.Contains("Завершено"));
        Assert.Equal("зал на ремонті", row.QuerySelector(".hld-row-sub")!.TextContent.Trim());
        Assert.NotNull(RowRight(cut, "Запропоновано"));
        Assert.NotNull(RowRight(cut, "Прийнято"));
    }

    [Fact]
    public void Proposed_HasNoAcceptedRow_AndNoUseBlock_AndReadsNoCharges()
    {
        using var culture = UiCultureScope.Use("uk");
        var charges = new FakeRentChargeClient(new RentUseSummary(3, 30000, 30000, 0, 0));

        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Proposed"), charges: charges);

        Assert.Null(RowRight(cut, "Прийнято"));
        Assert.Empty(cut.FindAll(".hld-use"));
        Assert.Equal(0, charges.Calls);
    }

    [Fact]
    public void AcceptedPaidLease_ShowsItsUse_FromTheChargesRaisedUnderIt_ScopedToTheStudio()
    {
        using var culture = UiCultureScope.Use("uk");
        var charges = new FakeRentChargeClient(new RentUseSummary(Classes: 6, BilledKopecks: 240000, SettledKopecks: 200000, DueKopecks: 40000, WaivedKopecks: 0));
        var lease = Item("Active");

        var cut = RenderDetail(new FakeHostLeaseClient(), lease, charges: charges);

        cut.WaitForAssertion(() => Assert.Equal("6", RowRight(cut, "Занять за дозволом")));
        Assert.NotNull(RowRight(cut, "Нараховано"));
        Assert.NotNull(RowRight(cut, "Сплачено"));
        Assert.NotNull(RowRight(cut, "Очікує оплати"));
        // A zero share is omitted, never a «0,00 ₴» row.
        Assert.Null(RowRight(cut, "Звільнено від оплати"));
        Assert.Equal(TenantGuid, charges.LastTenant?.Value);
        Assert.Equal(lease.Id, charges.LastLease?.Value);
    }

    [Fact]
    public void AcceptedLease_WithNoChargesYet_SaysSo_RatherThanARowOfZeros()
    {
        using var culture = UiCultureScope.Use("uk");
        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Active"), charges: new FakeRentChargeClient(new RentUseSummary(0, 0, 0, 0, 0)));

        cut.WaitForAssertion(() => Assert.Contains("Занять ще не було", cut.Find(".hld-use").TextContent));
        Assert.Null(RowRight(cut, "Нараховано"));
    }

    // DEC-096: a free lease raises no charges by design, so charges cannot say what it was used for.
    [Fact]
    public void FreeLease_HasNoUseBlock()
    {
        var charges = new FakeRentChargeClient(new RentUseSummary(0, 0, 0, 0, 0));
        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Active", rateKopecks: 0), charges: charges);

        Assert.Empty(cut.FindAll(".hld-use"));
        Assert.Equal(0, charges.Calls);
    }

    // A re-render while the use read is in flight must not start a second query for the same lease.
    [Fact]
    public async Task UseRead_IsIssuedOnce_EvenWhenTheSheetReRendersMidFlight()
    {
        var gate = new TaskCompletionSource<RentUseSummary>();
        var charges = new FakeRentChargeClient(pending: gate.Task);
        var lease = Item("Active");
        var cut = RenderDetail(new FakeHostLeaseClient(), lease, charges: charges);

        cut.Render(p => p.Add(c => c.Lease, lease));
        cut.Render(p => p.Add(c => c.Lease, lease));
        await cut.InvokeAsync(() => gate.SetResult(new RentUseSummary(2, 20000, 20000, 0, 0)));

        cut.WaitForAssertion(() => Assert.Contains("2", cut.Find(".hld-use").TextContent));
        Assert.Equal(1, charges.Calls);
    }

    [Fact]
    public void UseLoadFailure_SaysSo_AndLeavesTheDockUsable()
    {
        using var culture = UiCultureScope.Use("uk");
        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Active"), charges: new FakeRentChargeClient(fail: true));

        cut.WaitForAssertion(() => Assert.Contains("Не вдалося завантажити", cut.Find(".hld-use").TextContent));
        Assert.True(Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.Kind == DockKeyKind.Primary).Enabled);
    }

    // ---- the GRANTEE's side (#5953) ------------------------------------------------------------------

    [Fact]
    public void Grantee_Proposed_OffersAcceptAndDecline_NeverWithdrawOrEnd()
    {
        var cut = RenderDetail(new FakeHostLeaseClient(), side: HostLeaseSide.Grantee, granteeActorId: Guid.NewGuid());
        var dock = Services.GetRequiredService<ShellDockState>();

        var keys = dock.Current!.Keys!;
        Assert.Contains(keys, k => k.IconName == "back-arrow");
        Assert.Equal("Accept", Assert.Single(keys, k => k.Kind == DockKeyKind.Primary).Label);
        Assert.Contains(keys, k => k.Label == "Decline");
        Assert.DoesNotContain(keys, k => k.Label is "Withdraw" or "End");
        _ = cut;
    }

    // Asked of the domain, not assumed: Accept/Decline both call RequireProposed(), and ending a live grant
    // is scoped by tenant alone (EndHostLeaseCommand carries no actor) — so this side offers nothing here.
    [Theory]
    [InlineData("Active")]
    [InlineData("Declined")]
    [InlineData("Withdrawn")]
    [InlineData("Ended")]
    public void Grantee_NonProposed_OffersOnlyTheExitKey(string status)
    {
        var cut = RenderDetail(
            new FakeHostLeaseClient(), Item(status), side: HostLeaseSide.Grantee, granteeActorId: Guid.NewGuid());
        var dock = Services.GetRequiredService<ShellDockState>();

        var key = Assert.Single(dock.Current!.Keys!);
        Assert.Equal("back-arrow", key.IconName);
        _ = cut;
    }

    // #13161 — a lease that is the teacher's own rental, not yet begun, offers «Скасувати оренду», which turns the sheet into its step.
    [Fact]
    public async Task Grantee_ActiveRental_OffersCancel_WhichOpensTheStep()
    {
        var start = new DateTimeOffset(2099, 1, 10, 18, 0, 0, TimeSpan.Zero);
        var rental = new TeacherRentalCancellation(Guid.NewGuid(), start, start.AddHours(1), start.AddDays(-1), true, 0, [], true, null);
        Services.AddScoped<ITeacherRentalCancelClient>(_ => new OneRental(rental));
        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Active"), side: HostLeaseSide.Grantee, granteeActorId: Guid.NewGuid());
        var dock = Services.GetRequiredService<ShellDockState>();

        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Destructive);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.Single(cut.FindAll("[data-confirm-step]"));
        Assert.Empty(cut.FindAll(".hld-shell"));
    }

    [Fact]
    public void Grantee_ActiveLeaseThatIsNoRental_OffersNoCancel()
    {
        RenderDetail(new FakeHostLeaseClient(), Item("Active"), side: HostLeaseSide.Grantee, granteeActorId: Guid.NewGuid());

        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.Kind == DockKeyKind.Destructive);
    }

    private sealed class OneRental(TeacherRentalCancellation rental) : ITeacherRentalCancelClient
    {
        public Task<TeacherRentalCancellation?> GetForLeaseAsync(PlatformActorId actor, Guid leaseId, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherRentalCancellation?>(rental);

        public Task<TeacherRentalCancellation?> GetForRequestAsync(PlatformActorId actor, Guid requestId, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherRentalCancellation?>(rental);

        public Task<bool> CancelAsync(
            PlatformActorId actor, Guid requestId, RentalCancellationClassChoice choice, string? meetingLink, CancellationToken cancellationToken) =>
            Task.FromResult(true);
    }

    [Fact]
    public void Grantee_NamesTheStudio_NotThemselves()
    {
        // GetForGranteeAsync populates StudioName and leaves GranteeDisplayName empty — the reader knows
        // their own name. A sheet that named the grantee here would render the fallback label on every row.
        var lease = Item("Proposed") with { StudioName = "Sakura Yoga Studio", GranteeDisplayName = string.Empty };

        var cut = RenderDetail(new FakeHostLeaseClient(), lease, side: HostLeaseSide.Grantee, granteeActorId: Guid.NewGuid());

        Assert.Equal("Sakura Yoga Studio", cut.Find(".hld-hero-title").TextContent.Trim());
    }

    [Fact]
    public async Task Grantee_AcceptKey_SendsTheACTINGActorAndTheLeasesOwnTenant()
    {
        var signedIn = Guid.NewGuid();
        var lease = Item("Proposed") with { GranteeActorId = Guid.NewGuid() };
        var client = new FakeHostLeaseClient();
        HostLeaseDto? resolved = null;

        var cut = RenderDetail(client, lease, l => resolved = l, HostLeaseSide.Grantee, signedIn);
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        Assert.True(client.AcceptCalled);
        Assert.Equal(signedIn, client.AnsweredBy?.Value);
        // Never the id printed on the row — any caller could forge that into a DTO.
        Assert.NotEqual(lease.GranteeActorId, client.AnsweredBy?.Value);
        // The lease's OWN tenant, not the reader's: a dependent teacher has none.
        Assert.Equal(lease.StudioTenantId, client.AnsweredTenantId?.Value);
        // The state READ BACK, never one inferred here.
        Assert.Equal("Active", resolved?.Status);
    }

    [Fact]
    public async Task Grantee_DeclineKey_Declines_AndRaisesOnResolvedWithTheReadBackRow()
    {
        var client = new FakeHostLeaseClient();
        HostLeaseDto? resolved = null;

        var cut = RenderDetail(client, Item("Proposed"), l => resolved = l, HostLeaseSide.Grantee, Guid.NewGuid());
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Label == "Decline").OnClick.InvokeAsync());

        Assert.True(client.DeclineCalled);
        Assert.Equal("Declined", resolved?.Status);
    }

    [Fact]
    public async Task Grantee_RefusedAnswer_ShowsTheDomainReason_AndReEnablesTheDock()
    {
        // host_lease.not_the_grantee is the refusal this side can actually provoke — the handler's own
        // check, not a comment. A refusal must stay retryable (#2487/#2492).
        var client = new FakeHostLeaseClient(refusal: "host_lease.not_the_grantee");

        var cut = RenderDetail(client, Item("Proposed"), side: HostLeaseSide.Grantee, granteeActorId: Guid.NewGuid());
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        Assert.Single(cut.FindAll(".flow-inline-message-error"));
        Assert.True(Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).Enabled);
    }

    // #6328 — the counterparty's name links to their public page only when the read model says the page
    // would open (an Active profile / studio); otherwise it stays text, never a link the page would refuse.
    [Fact]
    public void Landlord_GranteeWithPublicProfile_NameLinksToTheirPage()
    {
        var cut = RenderDetail(new FakeHostLeaseClient(), Item() with { GranteeProfileSlug = "marta" });

        Assert.Equal("/p/marta", cut.Find(".hld-hero-title-link").GetAttribute("href"));
    }

    [Fact]
    public void Landlord_GranteeWithoutPublicProfile_NameIsPlainText()
    {
        var cut = RenderDetail(new FakeHostLeaseClient(), Item());

        Assert.Empty(cut.FindAll(".hld-hero-title-link"));
        Assert.Equal("Марта Дорошенко", cut.Find(".hld-hero-title").TextContent.Trim());
    }

    [Fact]
    public void Grantee_NameLinksToTheStudio_NeverToTheirOwnProfile()
    {
        var lease = Item() with { StudioName = "Лотос", StudioSlug = "lotos", GranteeProfileSlug = "marta" };

        var cut = RenderDetail(new FakeHostLeaseClient(), lease, side: HostLeaseSide.Grantee, granteeActorId: Guid.NewGuid());

        Assert.Equal("/s/lotos", cut.Find(".hld-hero-title-link").GetAttribute("href"));
    }

    // #6328 — a FREE lease raises no charges (DEC-096), so the use block is absent and the classes list is the
    // only record of use: it must render there, and each row hands its slot to the host.
    [Fact]
    public async Task AcceptedFreeLease_ListsItsClasses_AndARowTapOpensThatClass()
    {
        var yoga = Class("Хатха-йога", 2);
        var client = new FakeHostLeaseClient(classes: [yoga, Class("Інь-йога", 4)]);
        Guid? opened = null;

        var cut = RenderDetail(client, Item("Active", rateKopecks: 0), onOpenClass: id => opened = id);

        Assert.Equal(["Classes under this lease"], Headings(cut));
        var rows = cut.FindAll(".hld-class");
        Assert.Equal(["Хатха-йога", "Інь-йога"], rows.Select(r => r.QuerySelector(".hld-class-title")!.TextContent.Trim()).ToList());
        await cut.InvokeAsync(() => rows[0].Click());
        Assert.Equal(yoga.SlotId, opened);
    }

    [Fact]
    public void PaidLease_ClassRowCarriesItsCharge_AsTextNotATarget()
    {
        var client = new FakeHostLeaseClient(classes: [Class("Хатха-йога", 2, 60000, "Due")]);

        var cut = RenderDetail(client, Item("Active"));

        var row = Assert.Single(cut.FindAll(".hld-class"));
        var sub = row.QuerySelector(".hld-class-when")!.TextContent;
        Assert.Contains("awaiting payment", sub, StringComparison.Ordinal);
        Assert.Empty(row.QuerySelectorAll("a, button"));
    }

    [Fact]
    public void ProposedLease_ReadsNoClasses()
    {
        var client = new FakeHostLeaseClient(classes: [Class("Хатха-йога", 2)]);

        var cut = RenderDetail(client, Item("Proposed"));

        Assert.Equal(0, client.ClassCalls);
        Assert.Empty(cut.FindAll(".hld-class"));
    }

    [Fact]
    public void ManyClasses_RenderFive_AndACountedMoreControlRevealsTheRest()
    {
        var client = new FakeHostLeaseClient(classes: [.. Enumerable.Range(1, 7).Select(d => Class($"Class {d}", d))]);

        var cut = RenderDetail(client, Item("Active", rateKopecks: 0));

        Assert.Equal(5, cut.FindAll(".hld-class").Count);
        cut.Find(".hld-classes-more").Click();
        Assert.Equal(7, cut.FindAll(".hld-class").Count);
    }

    [Fact]
    public void FreeLease_NoClassesYet_SaysSoUnderTheClassesHeading()
    {
        var cut = RenderDetail(new FakeHostLeaseClient(classes: []), Item("Active", rateKopecks: 0));

        Assert.Equal(["Classes under this lease"], Headings(cut));
        Assert.Equal(1, Occurrences(cut.Markup, "No classes yet"));
    }

    // The use block already says «Занять ще не було» on a paid lease; the classes block must not repeat it.
    [Fact]
    public void PaidLease_NoClassesYet_IsSaidOnce_ByTheUseBlock()
    {
        var cut = RenderDetail(new FakeHostLeaseClient(classes: []), Item("Active"));

        Assert.Equal(["Use"], Headings(cut));
        Assert.Equal(1, Occurrences(cut.Markup, "No classes yet"));
    }

    private static List<string> Headings(IRenderedComponent<HostLeaseDetail> cut) =>
        [.. cut.FindAll(".hld-use-heading").Select(h => h.TextContent.Trim())];

    private static int Occurrences(string text, string value) =>
        (text.Length - text.Replace(value, string.Empty, StringComparison.Ordinal).Length) / value.Length;

    [Fact]
    public void ClassesLoadFailure_IsOneMutedLine_AndTheDockStays()
    {
        var cut = RenderDetail(new FakeHostLeaseClient(classesFail: true), Item("Active", rateKopecks: 0));
        var dock = Services.GetRequiredService<ShellDockState>();

        Assert.Contains("Could not load the classes", cut.Markup, StringComparison.Ordinal);
        Assert.True(Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).Enabled);
    }

    // #6726 — the sheet grammar: the lease's state is ONE outlined badge under the record rows.
    // Boards HostLeaseDetail* (D52-D1): the state is the last word of the hero's sub-line, not a badge under the rows.
    [Theory]
    [InlineData("Proposed", "awaiting a reply")]
    [InlineData("Active", "active")]
    [InlineData("Declined", "declined")]
    [InlineData("Withdrawn", "withdrawn")]
    [InlineData("Ended", "ended")]
    public void State_IsTheLastWordOfTheHeroSubLine_AndThereIsNoBadge(string status, string word)
    {
        var cut = RenderDetail(new FakeHostLeaseClient(), Item(status));

        Assert.EndsWith(" · " + word, cut.Find(".hld-hero-sub").TextContent.Trim());
        Assert.Empty(cut.FindAll(".hld-badge"));
    }

    [Fact]
    public void AnActiveLeasePastItsWindow_ReadsExpired_InTheSubLine()
    {
        var lease = Item("Active");
        var cut = RenderDetail(new FakeHostLeaseClient(), lease, nowUtc: lease.EffectiveToUtc.AddDays(1));

        Assert.EndsWith(" · expired", cut.Find(".hld-hero-sub").TextContent.Trim());
    }

    [Fact]
    public void TheGranteesOffer_ReadsOfferedToYou_AndSaysWhatAcceptingAllowsAndCosts()
    {
        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Proposed", rateKopecks: 30000) with { StudioName = "Breath Space", GranteeDisplayName = string.Empty },
            side: HostLeaseSide.Grantee, granteeActorId: Guid.NewGuid());

        Assert.EndsWith(" · offered to you", cut.Find(".hld-hero-sub").TextContent.Trim());
        var note = cut.Find(".hld-note").TextContent;
        Assert.Contains("in this hall", note);
        Assert.Contains("300", note);
    }

    [Fact]
    public void AFreeOffer_SaysItIsFree_NotAPrice()
    {
        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Proposed", rateKopecks: 0) with { HallName = null },
            side: HostLeaseSide.Grantee, granteeActorId: Guid.NewGuid());

        var note = cut.Find(".hld-note").TextContent;
        Assert.Contains("any hall of this space", note);
        Assert.EndsWith("It is free.", note.Trim());
    }

    [Fact]
    public void AProposedLease_ToTheLandlord_SaysItOpensNothingUntilAccepted_WithoutTheName()
    {
        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Proposed"));

        Assert.Equal("There is no reply yet. Until the permission is accepted it opens nothing.", cut.Find(".hld-note").TextContent.Trim());
        Assert.Equal("МД", cut.Find(".hld-av").TextContent.Trim());
    }

    [Fact]
    public async Task TheEndStep_SaysTheOtherPartyCannotPlaceNewClasses_ByTheirFirstName()
    {
        var cut = RenderDetail(new FakeHostLeaseClient(), Item("Active"));
        var dock = Services.GetRequiredService<ShellDockState>();
        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("Марта cannot place new ones.", cut.Find(".hld-note").TextContent));
    }

    // #5953 — the sheet takes the DTO plus the cell's captured clock, not either side's feed-item wrapper:
    // one lease is read by two cells whose row records differ, and a sheet typed on one could serve one side.
    private IRenderedComponent<HostLeaseDetail> RenderDetail(
        FakeHostLeaseClient client,
        HostLeaseDto? lease = null,
        Action<HostLeaseDto>? onResolved = null,
        HostLeaseSide side = HostLeaseSide.Landlord,
        Guid? granteeActorId = null,
        DateTimeOffset? nowUtc = null,
        FakeRentChargeClient? charges = null,
        Action<Guid>? onOpenClass = null)
    {
        Services.AddScoped<IHostLeaseClient>(_ => client);
        Services.AddScoped<IRentChargeClient>(_ => charges ?? new FakeRentChargeClient(new RentUseSummary(0, 0, 0, 0, 0)));

        return Render<HostLeaseDetail>(p => p
            .Add(c => c.Lease, lease ?? Item("Proposed"))
            .Add(c => c.NowUtc, nowUtc ?? DateTimeOffset.UtcNow)
            .Add(c => c.StudioTenantId, TenantGuid)
            .Add(c => c.Side, side)
            .Add(c => c.GranteeActorId, granteeActorId)
            .Add(c => c.OnResolved, (HostLeaseDto l) => onResolved?.Invoke(l))
            .Add(c => c.OnOpenClass, (Guid id) => onOpenClass?.Invoke(id)));
    }

    private static LeaseClassDto Class(string title, int day, long? kopecks = null, string? status = null) =>
        new(Guid.NewGuid(), title, StudioClock.FromWallClock(new DateTime(2026, 9, day, 18, 0, 0)), kopecks, status);

    private static HostLeaseDto Item(string status = "Proposed", long rateKopecks = 60000)
    {
        var now = DateTimeOffset.UtcNow;
        return new HostLeaseDto(
                Guid.NewGuid(), TenantGuid, StudioName: string.Empty, GranteeActorId: Guid.NewGuid(),
                GranteeDisplayName: "Марта Дорошенко", HallId: Guid.NewGuid(), HallName: "Great hall",
                EffectiveFromUtc: now.AddDays(1), EffectiveToUtc: now.AddDays(30),
                RateKopecks: rateKopecks, Status: status, ProposedAt: now,
                AcceptedAt: status == "Active" ? now : null,
                TerminatedAt: status is "Declined" or "Withdrawn" or "Ended" ? now : null,
                EndReasonCode: null);
    }

    // The right-hand value of the record row whose label reads `label`, or null when no such row exists.
    private static string? RowRight(IRenderedComponent<HostLeaseDetail> cut, string label) =>
        cut.FindAll(".hld-row")
            .FirstOrDefault(r => r.QuerySelector(".hld-row-tx")!.TextContent.Trim().StartsWith(label, StringComparison.Ordinal))
            ?.QuerySelector(".hld-row-rt")!.TextContent.Trim();

    // Boundaries exactly as ProposeHostLeasePage writes them: the studio's midnight on the first day, and
    // the studio's midnight AFTER the last one (EffectiveToUtc is exclusive).
    private static HostLeaseDto KyivWindowLease(bool accepted)
    {
        var from = StudioClock.StartOfDay(new DateTime(2026, 9, 7));
        var to = StudioClock.StartOfDay(new DateTime(2026, 9, 15));
        return Item("Active") with
        {
            EffectiveFromUtc = from,
            EffectiveToUtc = to,
            ProposedAt = StudioClock.FromWallClock(new DateTime(2026, 9, 6, 18, 0, 0)),
            AcceptedAt = accepted ? StudioClock.FromWallClock(new DateTime(2026, 9, 7, 9, 0, 0)) : null,
        };
    }

    private sealed class FakeRentChargeClient(RentUseSummary? use = null, bool fail = false, Task<RentUseSummary>? pending = null) : IRentChargeClient
    {
        public Task<RentLedgerDto> GetLedgerAsync(TenantId landlordTenantId, CancellationToken cancellationToken) => Task.FromResult(new RentLedgerDto([], [], 0, 0, 2026, 11));

        public int Calls { get; private set; }

        public TenantId? LastTenant { get; private set; }

        public HostLeaseId? LastLease { get; private set; }

        public Task<RentUseSummary> GetUseForLeaseAsync(TenantId landlordTenantId, HostLeaseId leaseId, CancellationToken ct)
        {
            Calls++;
            LastTenant = landlordTenantId;
            LastLease = leaseId;
            return pending
                ?? (fail
                    ? Task.FromException<RentUseSummary>(new TimeoutException("db down"))
                    : Task.FromResult(use!));
        }

        public Task<IReadOnlyList<RentChargeDto>> GetForLandlordAsync(TenantId landlordTenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => throw new NotSupportedException();


        public Task<IReadOnlyList<RentChargeDto>> GetForPractitionerAsync(PlatformActorId actorId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<RentChargeDto> SettleAsync(TenantId landlordTenantId, FlowOS.Modules.Leasing.Domain.RentCharges.RentChargeId id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<RentChargeDto> WaiveAsync(TenantId landlordTenantId, FlowOS.Modules.Leasing.Domain.RentCharges.RentChargeId id, string reasonCode, CancellationToken ct)
            => throw new NotSupportedException();
    }

    private sealed class FakeHostLeaseClient(string? refusal = null, IReadOnlyList<LeaseClassDto>? classes = null, bool classesFail = false) : IHostLeaseClient
    {
        public int ClassCalls { get; private set; }

        public Task<IReadOnlyList<LeaseClassDto>> GetClassesAsync(HostLeaseDto lease, CancellationToken cancellationToken)
        {
            ClassCalls++;
            return classesFail
                ? Task.FromException<IReadOnlyList<LeaseClassDto>>(new TimeoutException("db down"))
                : Task.FromResult(classes ?? []);
        }



        public bool WithdrawCalled { get; private set; }

        public bool EndCalled { get; private set; }

        public TenantId? LastTenantId { get; private set; }

        public string? LastReasonCode { get; private set; }

        public Task<HostLeaseDto> WithdrawAsync(TenantId studioTenantId, HostLeaseId id, CancellationToken cancellationToken)
        {
            WithdrawCalled = true;
            LastTenantId = studioTenantId;
            return Complete(id, "Withdrawn");
        }

        public Task<HostLeaseDto> EndAsync(TenantId studioTenantId, HostLeaseId id, string reasonCode, CancellationToken cancellationToken)
        {
            EndCalled = true;
            LastTenantId = studioTenantId;
            LastReasonCode = reasonCode;
            return Complete(id, "Ended", reasonCode);
        }

        private Task<HostLeaseDto> Complete(HostLeaseId id, string status, string? reasonCode = null)
        {
            if (refusal is not null)
                throw new InvalidOperationException(refusal);

            var now = DateTimeOffset.UtcNow;
            return Task.FromResult(new HostLeaseDto(
                id.Value, TenantGuid, string.Empty, Guid.NewGuid(), "Марта Дорошенко", null, null,
                now.AddDays(1), now.AddDays(30), 60000, status, now, null, now, reasonCode));
        }

        public Task<IReadOnlyList<HostLeaseDto>> GetForStudioAsync(TenantId studioTenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<HostLeaseDto>> GetForGranteeAsync(PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<LeaseCandidate>> GetLeaseCandidatesAsync(TenantId studioTenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostLeaseId> ProposeAsync(
            TenantId studioTenantId, PlatformActorId granteeActorId, Guid? hallId,
            DateTimeOffset effectiveFromUtc, DateTimeOffset effectiveToUtc, long rateKopecks,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        // #5953 — the grantee's two answers. Each records the ACTOR it was handed, because that is the
        // whole enforcement: the handler compares it against the row's GranteeActorId, so a sheet that
        // passed the row's own id would make every accept succeed and the consent direction a comment.
        public PlatformActorId? AnsweredBy { get; private set; }

        public TenantId? AnsweredTenantId { get; private set; }

        public bool AcceptCalled { get; private set; }

        public bool DeclineCalled { get; private set; }

        public Task<HostLeaseDto> AcceptAsync(
            TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
        {
            AcceptCalled = true;
            AnsweredBy = granteeActorId;
            AnsweredTenantId = studioTenantId;
            return Complete(id, "Active");
        }

        public Task<HostLeaseDto> DeclineAsync(
            TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
        {
            DeclineCalled = true;
            AnsweredBy = granteeActorId;
            AnsweredTenantId = studioTenantId;
            return Complete(id, "Declined");
        }
    }
}
