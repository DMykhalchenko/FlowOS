// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Scheduling;

// #13667 / DEC-451 — one DI scope per call (ADR-0014). Only a studio's own class: a shared membership is a space's plan, so a practitioner's class in a hall
// (booked by the actor, not by a client) never takes it.
public sealed class FamilyBookingClient(IServiceScopeFactory scopeFactory) : IFamilyBookingClient
{
    public async Task<FamilyBooking?> GetAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (await ResolveAsync(sp, slotId, actor, cancellationToken).ConfigureAwait(false) is not { } family)
            return null;

        var clients = sp.GetRequiredService<IClientRepository>();
        var bookings = sp.GetRequiredService<IBookingRepository>();
        var children = new List<FamilyChild>();
        foreach (var member in family.Membership.Members.Where(m => m.IsChild))
        {
            var child = await clients.FindAsync(new(member.ClientId.Value), family.TenantId, cancellationToken).ConfigureAwait(false);
            if (child is null)
                continue;

            var own = await bookings.GetByClientAsync(family.TenantId, new ClientId(child.Id.Value), 0, 200, cancellationToken).ConfigureAwait(false);
            var held = own.FirstOrDefault(b => b.SlotId.Value == slotId && b.Status == BookingStatus.Confirmed);
            children.Add(new FamilyChild(child.Id.Value, child.FirstName, held?.Id.Value));
        }

        if (children.Count == 0)
            return null;

        var ownDraw = await sp.GetRequiredService<UsableMembershipLookup>()
            .FindForAsync(family.TenantId, family.OwnerClientId, slotId, cancellationToken).ConfigureAwait(false);
        var membership = family.Membership;
        // A visit is written off after the class, so the earlier classes still ahead on this membership are already spoken for (as the booked sheet counts them).
        var onIt = await bookings.GetByMembershipAsync(family.TenantId, membership.Id.Value, cancellationToken).ConfigureAwait(false);
        var standing = onIt.Where(b => b.Status != BookingStatus.Cancelled).Select(b => b.SlotId.Value).ToList();
        var others = standing.Where(s => s != slotId).ToList();
        var earlier = await FlowOS.Web.Memberships.StudentMembershipsClient.CountAheadAsync(sp, others, family.Detail.StartUtc, cancellationToken).ConfigureAwait(false);

        var canBook = family.Detail.Status == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.BookingOpen) && family.Detail.StartUtc > sp.GetRequiredService<TimeProvider>().GetUtcNow();
        return new FamilyBooking(membership.PlanName, Math.Max(0, membership.RemainingVisits - earlier), membership.RemainingVisits + membership.ConsumedVisits.Count, membership.IsUnlimited, ownDraw == membership.Id.Value, children, canBook, standing.Count - others.Count);
    }

    public async Task<CancelOutcome> CancelAsync(Guid slotId, PlatformActorId actor, Guid bookingId, CancellationToken cancellationToken)
    {
        if (await GetAsync(slotId, actor, cancellationToken).ConfigureAwait(false) is not { } family || !family.Children.Any(c => c.BookingId == bookingId))
            return CancelOutcome.Failed;

        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IEventDetailClient>()
            .CancelAsync(slotId, bookingId, "student_cancelled", cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> BookAsync(Guid slotId, PlatformActorId actor, IReadOnlyCollection<Guid> childClientIds, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (await ResolveAsync(sp, slotId, actor, cancellationToken).ConfigureAwait(false) is not { } family)
            return 0;

        var booked = 0;
        var format = AttendanceModeDefaults.Parse(family.Detail.Format);
        foreach (var member in family.Membership.Members.Where(m => m.IsChild && childClientIds.Contains(m.ClientId.Value)))
        {
            try
            {
                await sp.GetRequiredService<CreateBookingHandler>().HandleAsync(
                    new CreateBookingCommand(family.TenantId, new ClientId(member.ClientId.Value), new SlotId(slotId), family.Detail.Capacity, TenantSuspended: false, BookerIsSlotInstructor: false,
                        SlotStartUtc: family.Detail.StartUtc,
                        SlotStatusIsBookingOpen: family.Detail.Status == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.BookingOpen),
                        SlotIsConfidential: family.Detail.Confidential,
                        BookedThrough: BookedThrough.App,
                        MembershipId: family.Membership.Id.Value,
                        SlotIsRegularClass: TrialEligibilityLookup.IsRegularClass(family.Detail.EventType),
                        SlotFormat: format,
                        AttendanceMode: format == ClassFormat.Hybrid ? AttendanceMode.InPerson : null)
                    { Author = BookingAuthor.Person },
                    cancellationToken).ConfigureAwait(false);
                booked++;
            }
            catch (InvalidOperationException ex)
            {
                // A full class or a second press: what was booked stays, and the sheet says who is in.
                sp.GetService<ILogger<FamilyBookingClient>>()?.LogInformation("Booking a child for slot {SlotId} refused: {Code}", slotId, ex.Message);
            }
        }

        if (booked > 0 && sp.GetService<OutboxDrainer>() is { } drainer)
        {
            try
            {
                await drainer.DrainAsync(100, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                sp.GetService<ILogger<FamilyBookingClient>>()?.LogWarning(ex, "Inline outbox drain after booking slot {SlotId} failed", slotId);
            }
        }

        return booked;
    }

    private static async Task<Resolved?> ResolveAsync(IServiceProvider sp, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        if (sp.GetService<IReleaseFlagGate>() is not { } flags || !flags.IsEnabled(ReleaseFlags.MembershipsShared))
            return null;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail?.TenantId is not { } tenantGuid || ActorSlotBooker.IsActorRouteOfHallClass(detail.Owner.Kind == SlotOwnerKind.Practitioner, detail.Confidential, flags))
            return null;

        var tenantId = new TenantId(tenantGuid);
        var owner = await sp.GetRequiredService<IClientRepository>().FindByLinkedActorAsync(tenantId, actor, cancellationToken).ConfigureAwait(false);
        if (owner is null)
            return null;

        var today = DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today);
        var areas = await sp.GetRequiredService<ISlotFormatLookup>().AreasAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);
        var memberships = await sp.GetRequiredService<IMembershipRepository>()
            .GetByClientAsync(tenantId, new MembershipClientId(owner.Id.Value), 0, 100, cancellationToken).ConfigureAwait(false);
        var membership = memberships
            .Where(m => m.ClientId.Value == owner.Id.Value && m.Members.Any(x => x.IsChild) && m.IsValidOn(today) && PlanScopes.Covers(m.Scope, areas))
            .OrderBy(m => m.ValidUntilDate)
            .FirstOrDefault();
        return membership is null ? null : new Resolved(tenantId, owner.Id.Value, detail, membership);
    }

    private sealed record Resolved(TenantId TenantId, Guid OwnerClientId, EventDetailDto Detail, Membership Membership);
}
