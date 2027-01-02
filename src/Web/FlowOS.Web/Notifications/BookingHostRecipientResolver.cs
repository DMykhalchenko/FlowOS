// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;

namespace FlowOS.Web.Notifications;

// #3871 — "who represents the studio for a notification about this slot", extracted from
// BookingHostNotifiedNotificationHandler so its cancellation sibling resolves the recipient through the
// SAME chain rather than a copy of it.
//
// Extracted rather than copied on purpose. Two handlers on two events of ONE aggregate, each holding its
// own twelve-line version of this chain, is precisely the shape that has silently diverged here before
// (#2507, #2530 — a sibling carrying a field its neighbour did not, both found by a build error long after
// the design was settled). A copy would not fail loudly when one side gains a resolution step; it would
// just quietly notify a different person for a cancellation than for the booking it cancels.
//
// The order, and why each step exists, is the decision recorded in #3645:
//   1. The slot's assigned instructor (ScheduleSlot.InstructorId), resolved to their LINKED actor
//      (StudioInstructor.LinkedActorId — set only once the practitioner accepts the studio's collaboration,
//      DEC-032). An instructor who has not linked yet has no notifiable identity.
//   2. Otherwise, for a class a practitioner holds in the studio's hall: that practitioner, and never the hall (D50-E6, #14063).
//      Otherwise (no instructor assigned, or assigned but not linked): the tenant's Host-role account via
//      ITenantHostResolver — the "who represents the studio when there is no named human" fallback (#3142).
//   3. Neither resolves (a studio with zero Host accounts): null. Nobody to notify is a studio
//      configuration state, not an error in handling the event.
//
// #4139 — it reports WHICH of the two branches answered, not only the actor id. The branch is the whole
// destination question: step 1's recipient is actor-scoped and may be in a different tenant entirely,
// step 2's is the notification's own tenant. An actor id cannot be asked which it was afterwards — the
// same person is a linked instructor in one studio and the Host of their own — so a caller that only
// received the id had no way back to the answer, and NotificationTarget was left guessing it from a
// template key that is identical in both cases (#4132's null, and why it was the honest answer then).
public sealed class BookingHostRecipientResolver
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly ITenantHostResolver _hostResolver;

    public BookingHostRecipientResolver(
        IScheduleSlotRepository slots,
        IStudioInstructorRepository instructors,
        ITenantHostResolver hostResolver)
    {
        _slots = slots;
        _instructors = instructors;
        _hostResolver = hostResolver;
    }

    public async Task<BookingHostRecipient?> ResolveAsync(
        TenantId tenantId, ScheduleSlotId slotId, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindAsync(slotId, tenantId, cancellationToken).ConfigureAwait(false);
        if (slot?.InstructorId is { } instructorId)
        {
            var instructor = await _instructors.FindAsync(instructorId, tenantId, cancellationToken).ConfigureAwait(false);
            if (instructor?.LinkedActorId is { } linkedActorId)
                return new BookingHostRecipient(linkedActorId, BookingHostRecipientKind.LinkedInstructor, slot.Owner.Kind == SlotOwnerKind.Practitioner);
        }

        if (slot is { Owner.Kind: SlotOwnerKind.Practitioner })
            return new BookingHostRecipient(new PlatformActorId(slot.Owner.Id), BookingHostRecipientKind.LinkedInstructor, PractitionersClass: true);

        var host = await _hostResolver.ResolveHostActorAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return host is { } hostActorId
            ? new BookingHostRecipient(hostActorId, BookingHostRecipientKind.TenantHost)
            : null;
    }
}
