// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using BookingSubjectKind = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind;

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
        if (slot is null || !OwnClass.IsOf(slot, viewer, sp.GetRequiredService<IReleaseFlagGate>()))
            return null;

        var entries = await sp.GetRequiredService<GetVenuelessClassRosterHandler>()
            .HandleAsync(new GetVenuelessClassRosterQuery(new BookingSlotId(slotId), slot.TenantId), cancellationToken).ConfigureAwait(false);

        // #11698 — a class in a rented hall has what its bookings' place keeps: payment orders, the students' notes and a queue. A class with no studio has none of them.
        var hall = slot.TenantId is { } place ? await HallFactsAsync(sp, place, slotId, entries, cancellationToken).ConfigureAwait(false) : HallFacts.None;

        var actors = entries.Select(e => e.ParticipantActorId).Concat(hall.Waiting.Select(w => w.Actor)).Distinct().ToList();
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
        string NameOf(Guid actor) => names.GetValueOrDefault(actor, string.Empty);
        var rows = entries
            .Select(e =>
            {
                var onSite = priced && e.PaidOnSiteAtUtc is not null;
                var (mark, kopecks, owed) = hall.Marks.TryGetValue(e.BookingId.Value, out var recorded)
                    ? recorded
                    : (onSite ? BookingPaymentMark.Paid : BookingPaymentMark.None, onSite ? price : 0, 0L);
                return new ClassRosterRow(
                    e.BookingId.Value, e.ParticipantActorId, NameOf(e.ParticipantActorId), FirstTime: false, e.Status, hall.Notes.GetValueOrDefault(e.BookingId.Value),
                    mark, Source: null, PaidKopecks: mark == BookingPaymentMark.Paid || owed > 0 ? kopecks : 0, FaceRef: faces.GetValueOrDefault(e.ParticipantActorId), OwedKopecks: owed, PayAtStudio: e.PayAtStudioChosen);
            })
            .ToList();
        rows = await MarkNamesakesAsync(sp, viewer, rows, cancellationToken).ConfigureAwait(false);
        var queue = hall.Waiting
            .Select(w => new ClassRosterQueueRow(w.Position, w.Actor, NameOf(w.Actor), faces.GetValueOrDefault(w.Actor)))
            .ToList();

        return new ClassRosterView(
            ClassRosterRole.LeaderAndSpace, slot.Capacity ?? 0, rows.Count, queue.Count,
            Paid: rows.Count(r => r.Payment == BookingPaymentMark.Paid), OnMembership: 0, Awaiting: rows.Count(r => r.Payment == BookingPaymentMark.AwaitingPayment),
            PaidKopecks: priced ? rows.Sum(r => r.PaidKopecks) : null, rows, queue);
    }

    // D52-X59/X59a — on her own class two people with one profile name are told apart by the phone tail. A row here is a person, not a space's record (its ClientId is the actor), so the
    // teacher's rule decides it (HostPhoneRule.TeacherAsync, the same as her «Подзвонити» on the student's card): no open edge or no share is «номер приховано».
    private static async Task<List<ClassRosterRow>> MarkNamesakesAsync(IServiceProvider sp, PlatformActorId viewer, List<ClassRosterRow> rows, CancellationToken cancellationToken)
    {
        var namesakes = Namesakes.Find([.. rows.Select(r => r.Name)]);
        if (namesakes.Count == 0)
            return rows;

        var marked = new List<ClassRosterRow>(rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            if (!namesakes.Contains(i))
            {
                marked.Add(rows[i]);
                continue;
            }

            string? tail;
            try
            {
                var phone = await FlowOS.Web.CRM.HostPhoneRule.TeacherAsync(sp, viewer, new PlatformActorId(rows[i].ClientId), cancellationToken).ConfigureAwait(false);
                tail = phone is null ? null : FlowOS.Web.Account.PhoneClaimMasks.Tail(phone);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                tail = null;
            }

            marked.Add(rows[i] with { Namesake = new NamesakeMark(tail) });
        }

        return marked;
    }

    // Waiting is in queue order, each with their OWN position — the one they are shown themselves, so a place held by somebody not listed here leaves a gap.
    private sealed record HallFacts(
        IReadOnlyDictionary<Guid, (BookingPaymentMark Mark, long Kopecks, long Owed)> Marks, IReadOnlyDictionary<Guid, string> Notes, IReadOnlyList<(int Position, Guid Actor)> Waiting)
    {
        public static HallFacts None { get; } = new(new Dictionary<Guid, (BookingPaymentMark, long, long)>(), new Dictionary<Guid, string>(), []);
    }

    private static async Task<HallFacts> HallFactsAsync(
        IServiceProvider sp, TenantId place, Guid slotId, IReadOnlyList<VenuelessRosterEntryDto> entries, CancellationToken cancellationToken)
    {
        var payments = sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>();
        var marks = new Dictionary<Guid, (BookingPaymentMark Mark, long Kopecks, long Owed)>();
        foreach (var entry in entries)
        {
            var status = await payments
                .HandleAsync(new GetPaymentStatusByOrderIdQuery(place, BookingPaymentOrderId.For(entry.BookingId.Value)), cancellationToken)
                .ConfigureAwait(false);
            marks[entry.BookingId.Value] = BookingPaymentMarkClient.ResolveSeat(status);
        }

        var notes = (await sp.GetRequiredService<GetSlotStudentNotesHandler>()
                .HandleAsync(new GetSlotStudentNotesQuery(place, new BookingSlotId(slotId)), cancellationToken).ConfigureAwait(false))
            .ToDictionary(n => n.BookingId.Value, n => n.Note);

        var waiting = (await sp.GetRequiredService<GetSlotWaitlistQueryHandler>()
                .HandleAsync(new GetSlotWaitlistQuery(place, new BookingSlotId(slotId)), cancellationToken).ConfigureAwait(false))
            .Where(w => w.SubjectKind == BookingSubjectKind.PlatformActor)
            .OrderBy(w => w.Position)
            .Select(w => (w.Position, w.ClientId))
            .ToList();

        return new HallFacts(marks, notes, waiting);
    }
}
