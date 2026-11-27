// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Web.Booking;

// #10828 layer 3g (D52-X43, boards EventOwnerSolo / DeskEventOwnerSolo) — «a class + the registered» for the teacher whose class has NO studio. ClassRosterClient cannot answer it: it is keyed by a tenant, and
// the bookings of such a class carry none and no CRM client — the person who booked is a platform actor. So the viewer is checked against the class's own owner, the names come from the people's own
// profiles, and what the class has no source for is not drawn: no notes, no «вперше», no payment mark, no queue (nothing creates a waiting list for a class with no studio), and no sum for a class that
// has no price. A fake is a test's: the default answer of an unknown viewer is null, as for ClassRosterClient.
public interface IOwnClassRosterClient
{
    /// <summary>The roster of a class that has no studio, for the practitioner who owns it; null for anyone else, and for a class that has a studio — so the answer never confirms the class has people.</summary>
    Task<ClassRosterView?> GetAsync(Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken);
}

public sealed class OwnClassRosterClient : IOwnClassRosterClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public OwnClassRosterClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<ClassRosterView?> GetAsync(Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.TenantId is not null || slot.Owner.Kind != SlotOwnerKind.Practitioner || slot.Owner.Id != viewer.Value)
            return null;

        var entries = await sp.GetRequiredService<GetVenuelessClassRosterHandler>()
            .HandleAsync(new GetVenuelessClassRosterQuery(new BookingSlotId(slotId)), cancellationToken).ConfigureAwait(false);

        var actors = entries.Select(e => e.ParticipantActorId).Distinct().ToList();
        var students = sp.GetRequiredService<FlowOS.Web.Student.IStudentClient>();
        var names = new Dictionary<Guid, string>();
        foreach (var actor in actors)
            names[actor] = (await students.GetOwnProfileAsync(new PlatformActorId(actor), cancellationToken).ConfigureAwait(false))?.DisplayName?.Trim() ?? string.Empty;

        var faces = await sp.GetRequiredService<FlowOS.Web.Profile.IPersonAvatarClient>()
            .GetManyAsync([.. actors.Select(a => new PlatformActorId(a))], cancellationToken).ConfigureAwait(false);

        // D52-X43a (#11577 layer 3) — «оплатили» and the sum count the payments the teacher MARKS herself, on the spot: a class with no studio has no order, so the mark is a fact on the booking and what a marked seat
        // paid is the class's own price. A class with no price has nothing to mark (a free class carries no mark, #5622) and no sum cell at all.
        var priced = slot.PriceKopecks is > 0;
        var price = priced ? slot.PriceKopecks!.Value : 0;
        var rows = entries
            .Select(e =>
            {
                var marked = priced && e.PaidOnSiteAtUtc is not null;
                return new ClassRosterRow(
                    e.BookingId.Value, e.ParticipantActorId, names.GetValueOrDefault(e.ParticipantActorId, string.Empty), FirstTime: false, e.Status, Note: null,
                    marked ? BookingPaymentMark.Paid : BookingPaymentMark.None, Source: null, PaidKopecks: marked ? price : 0, FaceRef: faces.GetValueOrDefault(e.ParticipantActorId));
            })
            .ToList();

        var paid = rows.Count(r => r.Payment == BookingPaymentMark.Paid);
        return new ClassRosterView(
            ClassRosterRole.LeaderAndSpace, slot.Capacity ?? 0, rows.Count, Queued: 0, Paid: paid, OnMembership: 0, Awaiting: 0,
            PaidKopecks: priced ? rows.Sum(r => r.PaidKopecks) : null, rows, Queue: []);
    }
}
