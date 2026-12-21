// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Localization;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.Conversations;

// #7874 (INV-PRIV-003). The two rules that make a reference chosen by the SENDER safe to draw for the READER. Conversations stores the
// reference and never resolves it (it does not know classes), so both rules live here, where Scheduling and Booking are joined.
//
//  · READER — the card shows only what this reader may already see of the class: it is public and open for booking, or they are booked
//    in it, or it is a class of the space they act for (or their own, as a practitioner). Anything else is the unavailable label.
//  · SENDER — a class may be attached only by someone who has a right to it: staff of the class's space (acting for it) or somebody
//    booked in it. Refused with the same key whether or not the class exists.
//
// A draft is never shown or attachable: it is not a class anyone has been told about yet.
public static class ClassCardAccess
{
    public const string ClassKind = ConversationCardKinds.Class;

    public static async Task<ClassCard?> ResolveForReaderAsync(
        IServiceProvider sp, PlatformActorId reader, ConversationParty readingAs, Guid classId, CancellationToken cancellationToken)
    {
        var slot = await FindAsync(sp, classId, cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.Status == ScheduleSlotStatus.Draft)
            return null;

        var cancelled = slot.Status == ScheduleSlotStatus.Cancelled;
        var isStaff = IsStaff(slot, reader, readingAs);

        // A cancelled class is told to the people it concerned — staff and everyone who held a booking — and nobody else: to a stranger it is as
        // gone as one that never was. «Held a booking» is ANY status, not Confirmed: cancelling a class cancels its bookings
        // (CancelBookingsForCancelledSlot), so a test for a confirmed one would hide the cancellation from exactly the people it was
        // cancelled on.
        var booked = isStaff
            ? true
            : cancelled
                ? await HeldABookingAsync(sp, slot, reader, cancellationToken).ConfigureAwait(false)
                : await OnlineJoinClient.IsConfirmedParticipantAsync(sp, slot, reader, cancellationToken).ConfigureAwait(false);

        var mayShow = cancelled ? booked : booked || !slot.ByInvitation;
        if (!mayShow)
            return null;

        // An online class has no hall: its `Location` is the literal «Online» the domain falls back to, which is no place to draw.
        var online = slot.Format == ClassFormat.Online;
        return new ClassCard(
            slot.Id.Value, slot.Title, slot.TimeRange?.StartUtc, slot.TimeRange?.EndUtc,
            online ? null : await PlaceOfAsync(sp, slot, cancellationToken).ConfigureAwait(false), slot.Status == ScheduleSlotStatus.Cancelled,
            online, await SpaceNameOfAsync(sp, slot, cancellationToken).ConfigureAwait(false));
    }

    public static async Task<bool> SenderMayAttachAsync(
        IServiceProvider sp, PlatformActorId author, ConversationParty writingAs, Guid classId, CancellationToken cancellationToken)
    {
        var slot = await FindAsync(sp, classId, cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.Status == ScheduleSlotStatus.Draft)
            return false;

        return IsStaff(slot, author, writingAs)
            || await OnlineJoinClient.IsConfirmedParticipantAsync(sp, slot, author, cancellationToken).ConfigureAwait(false);
    }

    // The same two ways a booking is keyed as `OnlineJoinClient` reads them (a CRM client linked to the person, or the person itself for a
    // venue-less class) — with no status filter.
    private static async Task<bool> HeldABookingAsync(
        IServiceProvider sp, ScheduleSlot slot, PlatformActorId person, CancellationToken cancellationToken)
    {
        var bookings = sp.GetRequiredService<IBookingRepository>();
        var slotGuid = slot.Id.Value;

        var own = await bookings.FindByActorSubjectAsync(person, cancellationToken).ConfigureAwait(false);
        if (own.Any(b => b.SlotId.Value == slotGuid))
            return true;

        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(person, cancellationToken).ConfigureAwait(false);
        foreach (var client in clients)
        {
            var theirs = await bookings.GetByClientAcrossTenantsAsync(new BookingClientId(client.Id.Value), cancellationToken).ConfigureAwait(false);
            if (theirs.Any(b => b.SlotId.Value == slotGuid))
                return true;
        }

        return false;
    }

    private static Task<ScheduleSlot?> FindAsync(IServiceProvider sp, Guid classId, CancellationToken cancellationToken) =>
        sp.GetRequiredService<IScheduleSlotRepository>().FindByIdAsync(new ScheduleSlotId(classId), cancellationToken);

    // Staff of the class's space only when the person is acting FOR that space — the caller has already checked the authority of the space
    // it passes (the same check that opened the conversation or let the message be written) — or the practitioner who owns the class.
    private static bool IsStaff(ScheduleSlot slot, PlatformActorId person, ConversationParty acting) =>
        slot.Owner.Kind switch
        {
            SlotOwnerKind.Studio => acting.IsSpace && acting.Id == slot.Owner.Id,
            SlotOwnerKind.Practitioner => slot.Owner.Id == person.Value,
            _ => false,
        };

    // The studio's public name — what the page of the class itself shows to anyone who may see the class, which is who reaches this line.
    private static async Task<string?> SpaceNameOfAsync(IServiceProvider sp, ScheduleSlot slot, CancellationToken cancellationToken) =>
        slot.TenantId is { } tenant
            ? (await sp.GetRequiredService<ITenantRepository>().FindAsync(tenant, cancellationToken).ConfigureAwait(false))?.Name
            : null;

    private static async Task<string?> PlaceOfAsync(IServiceProvider sp, ScheduleSlot slot, CancellationToken cancellationToken)
    {
        if (slot is { HallId: { } hallId, TenantId: { } tenant })
        {
            var hall = await sp.GetRequiredService<IHallRepository>().FindAsync(hallId, tenant, cancellationToken).ConfigureAwait(false);
            if (hall is not null)
                return hall.Name;
        }

        return string.IsNullOrWhiteSpace(slot.Location) ? null : slot.Location;
    }
}

// The profile a teacher attaches to their answer to a space's request. Conversations stores the reference ("teacher", the teacher's actor id) and never resolves it; both rules live here, with the profile.
//
//  · READER — the card shows what the teacher's public profile shows: a profile that may be linked to and is not hidden. Anything else is the unavailable label, so the card cannot be used to find out why.
//  · SENDER — only one's own profile: the id must be the author's own, and the profile must itself be showable.
public static class TeacherCardAccess
{
    public const string TeacherKind = ConversationCardKinds.Teacher;

    public static async Task<TeacherCard?> ResolveAsync(IServiceProvider sp, Guid teacherActorId, CancellationToken cancellationToken)
    {
        var teacher = new PlatformActorId(teacherActorId);
        var profile = await sp.GetRequiredService<IPractitionerProfileRepository>().FindByActorAsync(teacher, cancellationToken).ConfigureAwait(false);
        if (profile is null || !profile.IsLinkable)
            return null;

        var hidden = await sp.GetRequiredService<IPractitionerHiddenActors>().GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);
        if (hidden.Hides(profile.ActorId))
            return null;

        var catalogue = sp.GetRequiredService<IDisciplineTaxonomyReader>().GetAll();
        return new TeacherCard(
            profile.DisplayName, profile.Slug.Value,
            [.. profile.Disciplines.Select(d => DisciplineDisplayName.Resolve(d.Name, catalogue))],
            profile.Location?.City);
    }

    public static async Task<bool> SenderMayAttachAsync(IServiceProvider sp, PlatformActorId author, Guid teacherActorId, CancellationToken cancellationToken) =>
        author.Value == teacherActorId && await ResolveAsync(sp, teacherActorId, cancellationToken).ConfigureAwait(false) is not null;
}
