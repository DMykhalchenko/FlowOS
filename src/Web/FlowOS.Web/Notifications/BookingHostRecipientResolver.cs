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
//   2. Otherwise (no instructor assigned, or assigned but not linked): the tenant's Host-role account via
//      ITenantHostResolver — the "who represents the studio when there is no named human" fallback (#3142).
//   3. Neither resolves (a studio with zero Host accounts): null. Nobody to notify is a studio
//      configuration state, not an error in handling the event.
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

    public async Task<PlatformActorId?> ResolveAsync(
        TenantId tenantId, ScheduleSlotId slotId, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindAsync(slotId, tenantId, cancellationToken).ConfigureAwait(false);
        if (slot?.InstructorId is { } instructorId)
        {
            var instructor = await _instructors.FindAsync(instructorId, tenantId, cancellationToken).ConfigureAwait(false);
            if (instructor?.LinkedActorId is { } linkedActorId)
                return linkedActorId;
        }

        return await _hostResolver.ResolveHostActorAsync(tenantId, cancellationToken).ConfigureAwait(false);
    }
}
