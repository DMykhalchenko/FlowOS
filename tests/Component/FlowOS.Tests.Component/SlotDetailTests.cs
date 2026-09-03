// SPDX-License-Identifier: Apache-2.0
using Bunit;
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

        cut.WaitForAssertion(() => Assert.Contains("spd-badge--unavailable", cut.Markup));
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
        Assert.DoesNotContain("spd-badge--unavailable", cut.Markup);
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
    // The key's LABEL names the act, so it flips with state: an included slot offers «Прибрати з фіду»
    // (EN "Hide from feed"), an excluded one «Додати у фід». Component tests resolve EN copy.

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
        await cut.InvokeAsync(key.OnClick);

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

        await cut.InvokeAsync(dock.Current!.Keys!.Single(k => k.Label == "Hide from feed").OnClick);

        // Positive control in the same render: the toggle DID run (so a zero here means "not raised",
        // not "nothing happened at all").
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Label == "Add to feed"));
        Assert.Equal(0, changed);
    }

    private sealed class FakeScheduleAdminClient(bool unavailable) : IScheduleAdminClient
    {
        public Task<bool> HasPractitionerUnavailableConflictAsync(TenantId tenantId, Guid slotId, CancellationToken ct)
            => Task.FromResult(unavailable);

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
        public Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken ct, ScheduleEventType eventType = ScheduleEventType.Class, bool openForBooking = true) => throw new NotSupportedException();
        public Task<SlotEditDto?> GetSlotForEditAsync(TenantId tenantId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> UpdateSlotAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken ct, ScheduleEventType? eventType = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken ct, bool openForBooking = true) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CancelSlotAsync(TenantId tenantId, Guid slotId, string reasonCode, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<string> UploadSlotCoverImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleImportResult> ParseImportAsync(TenantId tenantId, string rawInput, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleImportConfirmRowResult>> ConfirmImportAsync(IReadOnlyList<ScheduleImportConfirmRow> rows, CancellationToken ct) => throw new NotSupportedException();
    }
}
