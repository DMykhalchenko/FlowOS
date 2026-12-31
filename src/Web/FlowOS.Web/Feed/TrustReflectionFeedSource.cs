// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingStatus = FlowOS.Modules.Booking.Domain.Entities.BookingStatus;

namespace FlowOS.Web.Feed;

// The pending-reflection rows of «Актуальне» (#2601) — the door to the trust form, which had none.
//
// Attendance knows WHICH acts still want an answer; Scheduling knows what the class was CALLED and
// where. Neither may reach into the other, so the two are joined here, in Web — the composition root is
// the one place the modules are allowed to meet (#1904; ADR-0015's outbox is live but this feed source is
// still a hand-built projection that queries Attendance directly rather than projecting an event — #3187).
// #2721 — the handler is resolved PER OPERATION from a fresh child scope (ADR-0014), never
// constructor-injected: a Scoped DbContext in Blazor Server lives for the whole CIRCUIT, so an injected
// handler shares one AttendanceDbContext with every component on screen and loses a race against them.
// It did: this source threw, SafeLoadAsync degraded it to empty, and the feed rendered calmly without the
// pending-reflection row — which is the ONLY door to /me/reflection/{id} (#2601), inside a window that
// closes in 24 hours and never reopens. A cell that lies quietly is worse than a cell that breaks.
//
// #3164 — it now surfaces a SECOND kind of door: a CONFIRMED BOOKER WHO NEVER GOT A PART. An auto-opened
// class (#3142) that times out seals with no student parts, so a booked-but-never-checked-in student is
// invisible to GetPendingReflectionsForSubjectQuery (which keys on holding a part, #3161) — yet the
// closing form's JoinBySelfAttest path (#3155/#3144) is built exactly for them. Finding them is the
// reverse of the closing form's own check: actor → CRM clients → confirmed bookings → the slot's sealed
// occurrence they hold no part in. Both kinds render as the same TrustReflectionFeedItem to /me/close.
internal sealed class TrustReflectionFeedSource : ITrustReflectionSource
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventDetailClient _events;
    private readonly IPersonAvatarClient _personAvatar;

    public TrustReflectionFeedSource(IServiceScopeFactory scopeFactory, IEventDetailClient events, IPersonAvatarClient personAvatar)
    {
        _scopeFactory = scopeFactory;
        _events = events;
        _personAvatar = personAvatar;
    }

    // A closing-form door to render: an occurrence the person may still settle, whether they hold a part
    // (pending/self-attestable, #3161) or only a confirmed booking (joinable, #3164).
    private readonly record struct ClosingDoor(Guid OccurrenceId, Guid SlotId, DateTimeOffset SealedAt, string? Discipline);

    public Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to) =>
        ReadAsync(actorId, from, to, byClassTime: false);

    /// <summary>The same questions for a calendar: those of the classes HELD inside the window, whenever they were closed (#13889).</summary>
    public Task<IReadOnlyList<IEventFeedItem>> GetByClassTimeAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to) =>
        ReadAsync(actorId, from, to, byClassTime: true);

    private async Task<IReadOnlyList<IEventFeedItem>> ReadAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, bool byClassTime)
    {
        var self = TrustSubjectRef.From(actorId);
        var now = DateTimeOffset.UtcNow;

        var doors = new List<ClosingDoor>();
        var seenOccurrences = new HashSet<Guid>();

        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            var sp = scope.ServiceProvider;

            // (1) Acts where the person holds a part still to settle — pending edges or a self-attestable
            // timeout (#3161). These carry a part, so they can never coincide with the join case below.
            var pending = await sp.GetRequiredService<GetPendingReflectionsForSubjectQueryHandler>()
                .HandleAsync(new GetPendingReflectionsForSubjectQuery(self, now), CancellationToken.None)
                .ConfigureAwait(false);
            foreach (var p in pending)
                if (seenOccurrences.Add(p.OccurrenceId))
                    doors.Add(new ClosingDoor(p.OccurrenceId, p.SlotId, p.SealedAt, p.Discipline));

            // (2) Acts the person confirmed-booked but never got a part in (#3164) — the reverse of the
            // closing form's own booking check, run from the person instead of the occurrence.
            foreach (var door in await ResolveJoinableClosingsAsync(sp, actorId, self, now).ConfigureAwait(false))
                if (seenOccurrences.Add(door.OccurrenceId))
                    doors.Add(door);
        }

        var recaps = new List<(ClosingDoor Door, EventDetailViewModel? Recap)>();
        foreach (var door in doors)
        {
            // A class is closed after it began, so one closed before the window opens is outside it by either clock, and its recap need not be read.
            if (door.SealedAt < from)
                continue;

            var recap = await _events.GetAsync(door.SlotId, CancellationToken.None).ConfigureAwait(false);

            // The act lies inside the caller's window or it does not belong on this axis: a source that ignores the span it was given is a source that will one day leak a row into a window
            // that never asked for it. The feed's axis is the moment of closing; the calendar's is the class's own hour, or a class closed after its month ended would be on neither month (#13889).
            var at = byClassTime ? recap?.StartUtc ?? door.SealedAt : door.SealedAt;
            if (at < from || at >= to)
                continue;

            recaps.Add((door, recap));
        }

        // #5698 — the instructor's face: batched over every recap resolved above, not one round-trip per
        // row (#2681's rule).
        var faces = await _personAvatar
            .GetManyAsync(
                [.. recaps
                    .Where(r => r.Recap?.InstructorActorId is not null)
                    .Select(r => new PlatformActorId(r.Recap!.InstructorActorId!.Value))
                    .Distinct()],
                CancellationToken.None)
            .ConfigureAwait(false);

        return recaps
            .Select(r => (IEventFeedItem)new TrustReflectionFeedItem(
                r.Door.OccurrenceId,
                r.Door.SlotId,
                r.Recap?.Title ?? r.Door.Discipline ?? string.Empty,
                r.Recap?.StudioName ?? string.Empty,
                r.Door.SealedAt,
                r.Recap?.InstructorActorId is { } actorId && faces.TryGetValue(actorId, out var face) ? face : null,
                r.Recap?.StartUtc,
                r.Recap?.EndUtc))
            .ToList();
    }

    // #3164 — the person's confirmed bookings whose class has sealed within the window and holds no part
    // for them. Mirrors TrustReflectionClient.HasConfirmedBookingAsync in reverse: there the occurrence is
    // known and the booking is looked up; here the bookings are known and the occurrence is looked up. A
    // booking carries a CRM ClientId, so the actor resolves to their client rows first (across tenants — a
    // student's classes span studios, #2601). The `no part` guard is what keeps this disjoint from (1):
    // once they self-attest or join, they hold a part and (1) owns the row.
    private static async Task<IReadOnlyList<ClosingDoor>> ResolveJoinableClosingsAsync(
        IServiceProvider sp, PlatformActorId actorId, TrustSubjectRef self, DateTimeOffset now)
    {
        var clients = sp.GetRequiredService<IClientRepository>();
        var bookings = sp.GetRequiredService<IBookingRepository>();
        var occurrences = sp.GetRequiredService<IActOccurrenceRepository>();

        var doors = new List<ClosingDoor>();
        var seen = new HashSet<Guid>();

        var myClients = await clients.GetByLinkedActorAcrossTenantsAsync(actorId, CancellationToken.None).ConfigureAwait(false);
        var myBookings = new List<FlowOS.Modules.Booking.Domain.Entities.Booking>();
        foreach (var client in myClients)
        {
            // Booking keys clients by its OWN ClientId value type (a Guid wrapper distinct from CRM's) — the
            // two never join except through the shared Guid, so the id crosses the boundary as a value.
            myBookings.AddRange(await bookings
                .GetByClientAcrossTenantsAsync(new BookingClientId(client.Id.Value), CancellationToken.None)
                .ConfigureAwait(false));
        }

        // #7480 — a class a practitioner gave in a rented hall is booked by the person's own PlatformActor under the
        // tenant of the place. A venue-less booking has no tenant to look the occurrence up by, so it stays out.
        myBookings.AddRange((await bookings.FindByActorSubjectAsync(actorId, CancellationToken.None).ConfigureAwait(false))
            .Where(b => b.TenantIdOrNull is not null));

        foreach (var booking in myBookings)
        {
            if (booking.Status != BookingStatus.Confirmed)
                continue;

            var occurrence = await occurrences
                .FindBySlotAsync(new SlotId(booking.SlotId.Value), booking.TenantId, CancellationToken.None)
                .ConfigureAwait(false);
            if (occurrence is null || occurrence.Status != OccurrenceStatus.Sealed || occurrence.SealedAt is null)
                continue;

            // The aggregate's own window (48h from ExpectedEndAt) — the same instant SelfAttestAfterSeal
            // and the closing form's GetAsync enforce, so the feed offers the door exactly while the
            // join would be accepted.
            if (!occurrence.IsReflectionWindowOpen(now))
                continue;

            // Holding a part means (1) already owns this row — a present or self-attestable participant
            // is not a join candidate.
            if (occurrence.Parts.Any(p => p.Subject == self))
                continue;

            // #13699 — they said they were not there: the question is over.
            if (occurrence.HasFinishedReflection(self))
                continue;

            // #6854 — the closing form is the plain «nothing to process» page for an act nobody else
            // attended (#6849), so the feed offers no door to it.
            if (!occurrence.HasPresentCoParticipantOf(self))
                continue;

            if (seen.Add(occurrence.Id.Value))
                doors.Add(new ClosingDoor(
                    occurrence.Id.Value, occurrence.SlotId.Value, occurrence.SealedAt.Value, occurrence.Discipline));
        }

        return doors;
    }
}
