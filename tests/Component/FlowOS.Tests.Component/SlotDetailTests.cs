// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #4471 — the studio-admin unavailable badge (Feature #4401). Read-only status, no dock key — the fake
// client below never sees a Slot.Id it wasn't asked about, so a wrong-slot leak would fail loudly.
public sealed class SlotDetailTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(1);

    private void UseClient(bool unavailable) => Services.AddScoped<IScheduleAdminClient>(_ => new FakeScheduleAdminClient(unavailable));

    [Fact]
    public void InstructorConflicted_RendersOutlinedUnavailableBadge()
    {
        UseClient(unavailable: true);
        var slot = new ScheduleSlotDto(Guid.NewGuid(), "Vinyasa Flow", Start, Start.AddHours(1), 10, "BookingOpen");

        var cut = Render<SlotDetail>(ps => ps
            .Add(p => p.Slot, slot)
            .Add(p => p.TenantId, Guid.NewGuid())
            .Add(p => p.StatusLabel, "Open"));

        cut.WaitForAssertion(() => Assert.Contains("sld-badge--unavailable", cut.Markup));
    }

    [Fact]
    public void InstructorNotConflicted_RendersNoBadge()
    {
        UseClient(unavailable: false);
        var slot = new ScheduleSlotDto(Guid.NewGuid(), "Vinyasa Flow", Start, Start.AddHours(1), 10, "BookingOpen");

        var cut = Render<SlotDetail>(ps => ps
            .Add(p => p.Slot, slot)
            .Add(p => p.TenantId, Guid.NewGuid())
            .Add(p => p.StatusLabel, "Open"));

        // A negative assertion needs a positive control in the same render — WaitForAssertion alone would
        // pass on a component that never finished loading at all (#3546/AGENTS.md → absence needs a control).
        cut.WaitForAssertion(() => Assert.Contains(slot.Title, cut.Markup));
        Assert.DoesNotContain("sld-badge--unavailable", cut.Markup);
    }

    // The dock's own «Скасувати»/«Відкрити запис» keys are unaffected by the badge — it is a pure add,
    // not a replacement of any existing surface. Not exercised in DEPTH here (that's SlotDetail's own
    // dock-key coverage, which predates this feature); this only guards against a regression where the
    // badge's async load path clobbers dock state on the same render tick.
    [Fact]
    public void UnavailableBadge_DoesNotRemoveTheCancelDockKey()
    {
        UseClient(unavailable: true);
        var slot = new ScheduleSlotDto(Guid.NewGuid(), "Vinyasa Flow", Start, Start.AddHours(1), 10, "BookingOpen");

        var cut = Render<SlotDetail>(ps => ps
            .Add(p => p.Slot, slot)
            .Add(p => p.TenantId, Guid.NewGuid())
            .Add(p => p.StatusLabel, "Open"));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Cancel class"));
    }

    // ── #5025 — the per-session public-iCal-feed toggle (TRC-ICAL-FEED-001) ────────────────────────────
    // The key's LABEL names the act, so it flips with state: an included slot offers «Прибрати зі стрічки»
    // (EN "Hide from feed"), an excluded one «Додати в стрічку». Component tests resolve EN copy.

    private FakeScheduleAdminClient UseRecordingClient()
    {
        var client = new FakeScheduleAdminClient(unavailable: false);
        Services.AddScoped<IScheduleAdminClient>(_ => client);
        return client;
    }

    private IRenderedComponent<SlotDetail> RenderSlot(ScheduleSlotDto slot) => Render<SlotDetail>(ps => ps
        .Add(p => p.Slot, slot)
        .Add(p => p.TenantId, Guid.NewGuid())
        .Add(p => p.StatusLabel, "Open"));

    private static ScheduleSlotDto Slot(string status, bool includeInPublicFeed) => new(
        Guid.NewGuid(), "Vinyasa Flow", Start, Start.AddHours(1), 10, status,
        IncludeInPublicFeed: includeInPublicFeed);

    [Fact]
    public void IncludedSlot_OffersTheHideKey()
    {
        UseRecordingClient();
        var cut = RenderSlot(Slot("BookingOpen", includeInPublicFeed: true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Hide from feed"));
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Label == "Add to feed");
    }

    [Fact]
    public void ExcludedSlot_OffersTheAddKey()
    {
        UseRecordingClient();
        var cut = RenderSlot(Slot("BookingOpen", includeInPublicFeed: false));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Add to feed"));
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Label == "Hide from feed");
    }

    // A Draft is on its way to BookingOpen, so the toggle is a pre-setting rather than a no-op — the one
    // state where "the feed cannot see it today" is deliberately NOT a reason to withhold the key.
    [Fact]
    public void DraftSlot_StillOffersTheFeedKey()
    {
        UseRecordingClient();
        var cut = RenderSlot(Slot("Draft", includeInPublicFeed: true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Hide from feed"));
    }

    // Cancel is terminal and the feed read requires BookingOpen, so on a cancelled class the key could
    // never change what a subscriber sees. The positive control is «Назад», present in every state.
    [Fact]
    public void CancelledSlot_OffersNoFeedKey()
    {
        UseRecordingClient();
        var cut = RenderSlot(Slot("Cancelled", includeInPublicFeed: true));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Back"));
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Label is "Hide from feed" or "Add to feed");
    }

    [Fact]
    public async Task PressingTheHideKey_SendsFalseAndFlipsTheLabel()
    {
        var client = UseRecordingClient();
        var slot = Slot("BookingOpen", includeInPublicFeed: true);
        var cut = RenderSlot(slot);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Hide from feed"));

        var key = dock.Current!.Keys!.Single(k => k.Label == "Hide from feed");
        await cut.InvokeAsync(key.OnClick.InvokeAsync);

        var call = Assert.Single(client.FeedCalls);
        Assert.Equal(slot.Id, call.SlotId);
        Assert.False(call.Include);
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Add to feed"));
    }

    // The sheet must SURVIVE the toggle. FeedPage.SlotChanged clears the selection, so raising OnChanged
    // here closes the sheet the user is still using — which is what the live click actually did before
    // the fix, while every test in this file passed, because none of them hosts SlotDetail inside
    // FeedPage. This asserts the callback is not raised at all, which is the part a test CAN hold.
    [Fact]
    public async Task PressingTheFeedKey_DoesNotRaiseOnChanged()
    {
        UseRecordingClient();
        var changed = 0;
        var slot = Slot("BookingOpen", includeInPublicFeed: true);
        var cut = Render<SlotDetail>(ps => ps
            .Add(p => p.Slot, slot)
            .Add(p => p.TenantId, Guid.NewGuid())
            .Add(p => p.StatusLabel, "Open")
            .Add(p => p.OnChanged, () => { changed++; }));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Hide from feed"));

        await cut.InvokeAsync(dock.Current!.Keys!.Single(k => k.Label == "Hide from feed").OnClick.InvokeAsync);

        // Positive control in the same render: the toggle DID run (so a zero here means "not raised",
        // not "nothing happened at all").
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Add to feed"));
        Assert.Equal(0, changed);
    }

    // ── #5233 — content parity with EventDetail: hero photo, teacher, hall, price ──────────────────────

    private IRenderedComponent<SlotDetail> RenderWithHostDetail(SlotHostDetailDto? hostDetail, string status = "BookingOpen")
    {
        Services.AddScoped<IScheduleAdminClient>(_ => new FakeScheduleAdminClient(unavailable: false, hostDetail));
        return RenderSlot(Slot(status, includeInPublicFeed: true));
    }

    [Fact]
    public void FullHostDetail_RendersPhotoTeacherHallAndPrice()
    {
        var detail = new SlotHostDetailDto(Guid.NewGuid(), "Olena", "Зал «Сакура»", HallPhotoUrl: null, CoverImageUrl: "/media/cover.jpg", PriceKopecks: 25000);
        var cut = RenderWithHostDetail(detail);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("/media/cover.jpg", cut.Markup);
            Assert.Contains("Olena", cut.Markup);
            Assert.Contains("Зал «Сакура»", cut.Markup);
            // #5803 — PublicPriceDisplay ("250 ₴"), same formatter EventDetail's price row uses.
            Assert.Contains("250 ₴", cut.Markup);
            Assert.DoesNotContain("UAH", cut.Markup);
        });
        Assert.Contains("sld-where-img", cut.Markup);
    }

    [Fact]
    public void NoHostDetail_RendersOnlyBaseRows_NoBrokenImageOrEmptyTeacherHallRows()
    {
        var cut = RenderWithHostDetail(hostDetail: null);

        // Positive control: the base rows (time + capacity) render regardless.
        cut.WaitForAssertion(() => Assert.Contains("sld-where-row", cut.Markup));
        // #6743 — no image at all draws nothing (no broken <img>, no grey tile), and no teacher/hall/price rows appear.
        Assert.DoesNotContain("sld-where-img", cut.Markup);
        Assert.DoesNotContain("<img", cut.Markup);
        Assert.Empty(cut.FindAll(".sld-person"));
        Assert.Empty(cut.FindAll(".sld-price"));
        Assert.Equal("h1", cut.Find(".sld-where-title").TagName.ToLowerInvariant());   // no teacher row → the title is the heading
    }

    // #6743 — EventDetail's layout: the teacher row heads the sheet, the time is the LAST thing on its row (flush
    // right), and there is no weekday name anywhere.
    [Fact]
    public void Layout_FollowsEventDetail_TeacherRow_TimeFlushRight_NoDayName()
    {
        var detail = new SlotHostDetailDto(Guid.NewGuid(), "Olena", "Зал «Сакура»", null, "/media/cover.jpg", 25000);
        var cut = RenderWithHostDetail(detail);

        cut.WaitForAssertion(() => Assert.Equal("Olena", cut.Find(".sld-person h1").TextContent.Trim()));
        Assert.Equal("div", cut.Find(".sld-where-title").TagName.ToLowerInvariant());
        Assert.Equal(new[] { "sld-where-date", "sld-where-time" },
            cut.Find(".sld-where-when").Children.Select(e => e.ClassName!).ToArray());
        Assert.Equal(new[] { "sld-where-row", "sld-where-row", "sld-where-row", "sld-where-row" },
            cut.Find(".sld-where-tx").Children.Skip(1).Select(e => e.ClassName!).ToArray());
        Assert.Contains("250 ₴", cut.Find(".sld-price-value").TextContent);
        Assert.Empty(cut.FindAll(".sld-hero-sub"));
    }

    [Fact]
    public void ZeroPrice_RendersFreeLabel_NotAnAmount()
    {
        var detail = new SlotHostDetailDto(Guid.NewGuid(), InstructorDisplayName: null, HallName: null, HallPhotoUrl: null, CoverImageUrl: null, PriceKopecks: 0);
        var cut = RenderWithHostDetail(detail);

        cut.WaitForAssertion(() => Assert.Contains("Free", cut.Markup));
    }

    [Fact]
    public void NullPrice_RendersNoPriceRowAtAll()
    {
        var slot = Slot("BookingOpen", includeInPublicFeed: true);
        Services.AddScoped<IScheduleAdminClient>(_ => new FakeScheduleAdminClient(unavailable: false,
            new SlotHostDetailDto(Guid.NewGuid(), InstructorDisplayName: null, HallName: null, HallPhotoUrl: null, CoverImageUrl: null, PriceKopecks: null)));
        var cut = RenderSlot(slot);

        // Positive control in the same render: the sheet DID finish loading (title present).
        cut.WaitForAssertion(() => Assert.Contains(slot.Title, cut.Markup));
        Assert.DoesNotContain("Free", cut.Markup);
        Assert.DoesNotContain("UAH", cut.Markup);
    }

    // The whole reason GetSlotHostDetailQuery had to be its own query rather than reusing an existing
    // one: a host managing a Draft class must still see its content, same as any other status.
    [Fact]
    public void DraftSlot_StillRendersHostDetailContent()
    {
        var detail = new SlotHostDetailDto(Guid.NewGuid(), "Danylo", "Студія А", HallPhotoUrl: null, CoverImageUrl: null, PriceKopecks: null);
        var cut = RenderWithHostDetail(detail, status: "Draft");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Danylo", cut.Markup);
            Assert.Contains("Студія А", cut.Markup);
        });
    }

    // #6721 — the sheet grammar (DetailSheet/spec.md): the status is a badge under the facts, not the hero's text,
    // and a sheet whose subject ended or was cancelled keeps exactly ONE badge at full ink.
    private static ScheduleSlotDto PastSlot(string status) => new(
        Guid.NewGuid(), "Vinyasa Flow", DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(-2).AddHours(1), 10, status);

    [Fact]
    public void StatusIsABadge_NotTheHeroContext()
    {
        UseClient(unavailable: false);
        var cut = RenderSlot(Slot("BookingOpen", includeInPublicFeed: true));

        cut.WaitForAssertion(() => Assert.Equal("Open", cut.Find(".sld-badges .sld-badge--ok").TextContent));
        Assert.Empty(cut.FindAll(".sld-hero-ctx"));   // #6743 — no «Заняття» kind line, the status is not up there either
        Assert.Empty(cut.FindAll(".sld-badge[role=status]"));
    }

    [Fact]
    public void EndedSlot_TimeStateIsOchre_RecordStateGoesGrey()
    {
        UseClient(unavailable: false);
        var cut = RenderSlot(PastSlot("BookingOpen"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sld-badge--ended")));   // #6743 — coloured, not neutral ink
        Assert.Equal("status", cut.Find(".sld-badge--ended").GetAttribute("role"));
        Assert.Single(cut.FindAll(".sld-badge--grey"));
        Assert.Empty(cut.FindAll(".sld-badge--ok"));
    }

    [Fact]
    public void CancelledSlot_CancelledWinsOverItsOwnEnd_NoTimeStateBadge()
    {
        UseClient(unavailable: false);
        var cut = RenderSlot(PastSlot("Cancelled"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sld-badge--term")));
        Assert.Empty(cut.FindAll(".sld-badge[role=status]"));
        Assert.Equal("Open", cut.Find(".sld-badge--term").TextContent);
    }

    [Fact]
    public void UnavailableBadge_JoinsTheSameRow_AndGoesGreyOnATerminalSheet()
    {
        UseClient(unavailable: true);
        var cut = RenderSlot(PastSlot("BookingOpen"));

        cut.WaitForAssertion(() => Assert.Contains("sld-badge--unavailable", cut.Markup));
        Assert.Single(cut.FindAll(".sld-badges"));
        Assert.Contains("sld-badge--grey", cut.Find(".sld-badge--unavailable").ClassName);
    }

    // ── D41-F6a (#7752) — «Скасувати» is a STEP of this sheet, not a change of the key's label ─────────────────
    private ShellNotices Notices => Services.GetRequiredService<ShellNotices>();

    private IReadOnlyList<DockKey> Keys => Services.GetRequiredService<ShellDockState>().Current!.Keys!;

    private async Task OpenTheStepAsync(IRenderedComponent<SlotDetail> cut)
    {
        cut.WaitForAssertion(() => Assert.Contains(Keys, k => k.Role == DockRoles.ConfirmOpener));
        var opener = Keys.Single(k => k.Role == DockRoles.ConfirmOpener);
        await cut.InvokeAsync(opener.OnClick.InvokeAsync);
        cut.WaitForAssertion(() => Assert.Contains(Keys, k => k.Role == DockRoles.Confirm));
    }

    [Fact]
    public async Task TheCancelKey_OnlyOpensTheStep_AndIsNotDanger()
    {
        var client = UseRecordingClient();
        var cut = RenderSlot(Slot("BookingOpen", includeInPublicFeed: true));
        cut.WaitForAssertion(() => Assert.Contains(Keys, k => k.Role == DockRoles.ConfirmOpener));
        Assert.Equal(DockKeyKind.Default, Keys.Single(k => k.Role == DockRoles.ConfirmOpener).Kind);

        await OpenTheStepAsync(cut);

        Assert.Empty(client.CancelCalls);
    }

    [Fact]
    public async Task TheStep_ReplacesTheBody_AndTheDockIsBackAndTheDestructiveKey()
    {
        UseRecordingClient();
        var cut = RenderSlot(Slot("BookingOpen", includeInPublicFeed: true));

        await OpenTheStepAsync(cut);

        Assert.Contains("Cancel this class?", cut.Markup);
        Assert.DoesNotContain("sld-where", cut.Markup);
        Assert.Equal([DockRoles.Back, DockRoles.Confirm], Keys.Select(k => k.Role));
        Assert.Equal("Cancel the class", Keys[1].Label);
        Assert.Equal(DockKeyKind.Danger, Keys[1].Kind);
    }

    [Fact]
    public async Task TheDestructiveKey_IsUnavailableUntilAReasonIsWritten_AndTheHintSaysWhy()
    {
        var client = UseRecordingClient();
        var cut = RenderSlot(Slot("BookingOpen", includeInPublicFeed: true));
        await OpenTheStepAsync(cut);

        Assert.False(Keys[1].Enabled);
        Assert.Contains("Write the reason", cut.Find(".fcs-hint").TextContent);

        await cut.InvokeAsync(() => cut.Find("input.sld-input").Input("Teacher is ill"));

        cut.WaitForAssertion(() => Assert.True(Keys[1].Enabled));
        Assert.Empty(cut.FindAll(".fcs-hint"));
        Assert.Empty(client.CancelCalls);
    }

    [Fact]
    public async Task Confirming_CancelsWithTheReason_ClosesTheSheet_AndAnnouncesIt()
    {
        var client = UseRecordingClient();
        var changed = 0;
        var slot = Slot("BookingOpen", includeInPublicFeed: true);
        var cut = Render<SlotDetail>(ps => ps
            .Add(p => p.Slot, slot)
            .Add(p => p.TenantId, Guid.NewGuid())
            .Add(p => p.StatusLabel, "Open")
            .Add(p => p.OnChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => { changed++; })));
        await OpenTheStepAsync(cut);
        await cut.InvokeAsync(() => cut.Find("input.sld-input").Input("Teacher is ill"));
        cut.WaitForAssertion(() => Assert.True(Keys[1].Enabled));

        await cut.InvokeAsync(Keys[1].OnClick.InvokeAsync);

        var call = Assert.Single(client.CancelCalls);
        Assert.Equal((slot.Id, "Teacher is ill"), call);
        Assert.Equal(1, changed);
        Assert.Equal("Class cancelled", Notices.Announcement);
    }

    [Fact]
    public async Task Back_ReturnsTheBody_AndTheSheetsOwnDock_WithoutCancellingAnything()
    {
        var client = UseRecordingClient();
        var cut = RenderSlot(Slot("BookingOpen", includeInPublicFeed: true));
        await OpenTheStepAsync(cut);

        await cut.InvokeAsync(Keys.Single(k => k.Role == DockRoles.Back).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.Contains("sld-where", cut.Markup));
        Assert.Contains(Keys, k => k.Role == DockRoles.ConfirmOpener);
        Assert.DoesNotContain(Keys, k => k.Role == DockRoles.Confirm);
        Assert.Empty(client.CancelCalls);
        Assert.Null(Notices.Announcement);
    }

    [Fact]
    public async Task ARefusal_StaysOnTheStep_SaysSo_AndAnnouncesNothing()
    {
        var client = UseRecordingClient();
        client.CancelRefusal = "schedule.slot_already_started";
        var changed = 0;
        var cut = Render<SlotDetail>(ps => ps
            .Add(p => p.Slot, Slot("BookingOpen", includeInPublicFeed: true))
            .Add(p => p.TenantId, Guid.NewGuid())
            .Add(p => p.StatusLabel, "Open")
            .Add(p => p.OnChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => { changed++; })));
        await OpenTheStepAsync(cut);
        await cut.InvokeAsync(() => cut.Find("input.sld-input").Input("Teacher is ill"));
        cut.WaitForAssertion(() => Assert.True(Keys[1].Enabled));

        await cut.InvokeAsync(Keys[1].OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.Equal("alert", cut.Find(".flow-inline-message").GetAttribute("role")));
        Assert.Contains("Cancel this class?", cut.Markup);
        Assert.Equal(0, changed);
        Assert.Null(Notices.Announcement);
    }

    private sealed class FakeScheduleAdminClient(bool unavailable, SlotHostDetailDto? hostDetail = null) : IScheduleAdminClient
    {
        public Task<bool> HasPractitionerUnavailableConflictAsync(TenantId tenantId, Guid slotId, CancellationToken ct)
            => Task.FromResult(unavailable);

        // #5233 — null is a legitimate answer (no extra content resolved); SlotDetail's markup tolerates
        // it throughout. Tests that need actual hero/teacher/hall/price content pass one in.
        public Task<SlotHostDetailDto?> GetSlotHostDetailAsync(TenantId tenantId, Guid slotId, CancellationToken ct)
            => Task.FromResult(hostDetail);

        // #5025 — records what the toggle actually sent. A dock key that reports success while the command
        // never fires is the failure mode SlotDetail's own #4471 note warns about, so the assertion is on
        // this list, never on the key's label alone.
        public List<(Guid SlotId, bool Include)> FeedCalls { get; } = [];

        public Task<ScheduleSlotDto> SetSlotIncludeInPublicFeedAsync(TenantId tenantId, Guid slotId, bool includeInPublicFeed, CancellationToken ct)
        {
            FeedCalls.Add((slotId, includeInPublicFeed));
            return Task.FromResult(new ScheduleSlotDto(slotId, "Vinyasa Flow", Start, Start.AddHours(1), 10, "BookingOpen",
                IncludeInPublicFeed: includeInPublicFeed));
        }

        public Task<FlowOS.BuildingBlocks.Application.Pagination.PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken ct, ScheduleEventType eventType = ScheduleEventType.Class, bool openForBooking = true, PlatformActorId? createdByActorId = null, bool byInvitation = false, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null) => throw new NotSupportedException();

        public Task<Guid> CreateSlotDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset? startUtc, DateTimeOffset? endUtc, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken ct, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> CreateVenuelessSeriesAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, FlowOS.Modules.Scheduling.Domain.ValueObjects.RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken ct, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CreateVenuelessSlotAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken ct, ScheduleEventType eventType = ScheduleEventType.Class, bool byInvitation = false, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null) => throw new NotSupportedException();
        public Task<SlotEditDto?> GetSlotForEditAsync(TenantId tenantId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<SlotEditDto?> GetVenuelessSlotForEditAsync(PlatformActorId actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> UpdateSlotAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken ct, ScheduleEventType? eventType = null) => throw new NotSupportedException();
        public Task<SeriesEditResult> UpdateSlotSeriesAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string? discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ScheduleSlotDto> UpdateVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, long? priceKopecks, string? description, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken ct, bool openForBooking = true, PlatformActorId? createdByActorId = null, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenOwnSlotAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task DiscardOwnDraftAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> PlaceDraftInLeasedHallAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studioTenantId, Guid hallId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        // D41-F6a (#7752) — what the confirmation step actually sent, and a way to make it refuse.
        public List<(Guid SlotId, string Reason)> CancelCalls { get; } = [];
        public string? CancelRefusal { get; set; }

        public Task<ScheduleSlotDto> CancelSlotAsync(TenantId tenantId, Guid slotId, string reasonCode, CancellationToken ct)
        {
            if (CancelRefusal is not null)
                throw new InvalidOperationException(CancelRefusal);
            CancelCalls.Add((slotId, reasonCode));
            return Task.FromResult(new ScheduleSlotDto(slotId, "Vinyasa Flow", Start, Start.AddHours(1), 10, "Cancelled"));
        }
        public Task<ScheduleSlotDto> CancelVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string reasonCode, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<string> UploadSlotCoverImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleImportResult> ParseImportAsync(TenantId tenantId, string rawInput, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleImportConfirmRowResult>> ConfirmImportAsync(IReadOnlyList<ScheduleImportConfirmRow> rows, CancellationToken ct) => throw new NotSupportedException();
    }
}
