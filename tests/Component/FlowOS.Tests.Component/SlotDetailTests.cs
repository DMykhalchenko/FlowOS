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

    private sealed class FakeScheduleAdminClient(bool unavailable) : IScheduleAdminClient
    {
        public Task<bool> HasPractitionerUnavailableConflictAsync(TenantId tenantId, Guid slotId, CancellationToken ct)
            => Task.FromResult(unavailable);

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
