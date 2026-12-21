// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

// ADR-0014: every operation resolves its handlers and repositories from a fresh DI child scope.
public sealed class TeacherRentalCancelClient : ITeacherRentalCancelClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;

    public TeacherRentalCancelClient(IServiceScopeFactory scopeFactory, TimeProvider? clock = null)
    {
        _scopeFactory = scopeFactory;
        _clock = clock ?? TimeProvider.System;
    }

    public Task<TeacherRentalCancellation?> GetForLeaseAsync(PlatformActorId actor, Guid leaseId, CancellationToken cancellationToken) =>
        PreviewAsync(actor, r => r.HostLeaseId == HostLeaseId.From(leaseId), cancellationToken);

    public Task<TeacherRentalCancellation?> GetForRequestAsync(PlatformActorId actor, Guid requestId, CancellationToken cancellationToken) =>
        PreviewAsync(actor, r => r.Id == HallRentalRequestId.From(requestId), cancellationToken);

    private async Task<TeacherRentalCancellation?> PreviewAsync(
        PlatformActorId actor, Func<HallRentalRequest, bool> which, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var request = (await sp.GetRequiredService<IHallRentalRequestRepository>()
                .ListForRequesterAsync(actor, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(r => which(r) && r.Status == HallRentalStatus.Confirmed);

        var now = _clock.GetUtcNow();
        // A window that has begun cannot be cancelled (#12077), so there is nothing to show.
        if (request is null || request.WindowStartUtc <= now)
            return null;

        var preview = await sp.GetRequiredService<CancelHallRentalOperation>()
            .PreviewAsync(request.TenantId, request.Id, RentalParty.Requester, actor, cancellationToken).ConfigureAwait(false);

        var classes = new List<TeacherRentalClass>();
        var starts = new List<DateTimeOffset>();
        if (preview.ClassIds.Count > 0)
        {
            var slots = sp.GetRequiredService<IScheduleSlotRepository>();
            var booked = await sp.GetRequiredService<IBookingRepository>()
                .CountConfirmedForSlotsAsync([.. preview.ClassIds.Select(id => new SlotId(id))], cancellationToken).ConfigureAwait(false);
            foreach (var id in preview.ClassIds)
            {
                var slot = await slots.FindByIdAsync(new ScheduleSlotId(id), cancellationToken).ConfigureAwait(false);
                if (slot is null)
                    continue;

                classes.Add(new TeacherRentalClass(id, slot.Title, slot.ScheduledRange.StartUtc, booked.GetValueOrDefault(new SlotId(id))));
                starts.Add(slot.ScheduledRange.StartUtc);
            }
        }

        var fits = true;
        string? link = null;
        if (starts.Count > 0)
        {
            // All the classes at once: two of them in one week take two places of its limit (D18-T5).
            fits = (await sp.GetRequiredService<GetOnlineWeekQuotaHandler>()
                .HandleAsync(new GetOnlineWeekQuotaQuery(null, actor, starts), cancellationToken).ConfigureAwait(false)).IsFree;
            link = (await sp.GetRequiredService<IPractitionerProfileRepository>()
                .FindByActorAsync(actor, cancellationToken).ConfigureAwait(false))?.DefaultMeetingLink;
        }

        return new TeacherRentalCancellation(
            request.Id.Value,
            request.WindowStartUtc,
            request.WindowEndUtc,
            request.WindowStartUtc.AddHours(-request.FreeCancelHours),
            preview.IsFreeToCancel,
            preview.IsFreeToCancel ? 0 : await DueAsync(sp, request, actor, cancellationToken).ConfigureAwait(false),
            classes,
            fits,
            link);
    }

    public async Task<bool> CancelAsync(
        PlatformActorId actor, Guid requestId, RentalCancellationClassChoice choice, string? meetingLink, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var request = (await sp.GetRequiredService<IHallRentalRequestRepository>()
                .ListForRequesterAsync(actor, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(r => r.Id == HallRentalRequestId.From(requestId));
        if (request is null)
            return false;

        await sp.GetRequiredService<CancelHallRentalOperation>().HandleAsync(
            new CancelHallRentalOperationCommand(request.TenantId, request.Id, RentalParty.Requester, actor, choice, meetingLink),
            cancellationToken).ConfigureAwait(false);
        return true;
    }

    // The charge is what is owed, not the price of the request: it may be settled or waived already. Before the outbox has raised it there
    // is none, and then the price stands unless the hall is free for this person.
    private static async Task<long> DueAsync(
        IServiceProvider sp, HallRentalRequest request, PlatformActorId actor, CancellationToken cancellationToken)
    {
        var charge = await sp.GetRequiredService<IRentChargeRepository>()
            .FindByOccurrenceAsync(request.TenantId, RentCharge.RentalOccurrenceRef(request.Id.Value), cancellationToken).ConfigureAwait(false);
        if (charge is not null)
            return charge.Status == RentChargeStatus.Due ? charge.AmountKopecks : 0;

        var terms = await sp.GetRequiredService<IRentalTermsRepository>()
            .ResolveAsync(request.TenantId, request.HallId, cancellationToken).ConfigureAwait(false);
        return terms?.IsFreeFor(actor.Value) == true ? 0 : request.PriceKopecks ?? 0;
    }
}
