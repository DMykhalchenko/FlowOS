// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Orders;

namespace FlowOS.Web.Payments;

// DEC-148 rule 2 (#6362) — the order for exactly one walk-in on exactly one class, the twin of
// BookingPaymentOrderId for a participant who has no booking. Attendance must not reference Payments and
// Payments knows nothing about walk-ins, so this opaque subject ref is the ONLY link between a settlement and
// the part it wakes: every consumer that starts from a payment and needs the walk-in back must use this exact
// format, or a paid walk-in silently stays asleep.
//
// Keyed by the SLOT and the person's platform actor, not by a part id: the part has no identity a checkout
// could learn before it exists, a walk-in is always platform-rooted (act.walk_in_requires_platform_subject),
// and one person holds at most one part per class — so the pair is the walk-in. "N" format, so the two Guids
// cannot be confused with each other's hyphens.
//
// Not in the unattempted-order sweep's prefix list (Program.cs → AddPaymentsInfrastructure), deliberately: an
// unpaid walk-in order stays owed — the class may be paid after it ends — and nothing here listens for
// OrderAbandonedWithoutAttempt.
public static class WalkInPaymentOrderId
{
    public const string Prefix = "walk-in-";

    public static string For(Guid slotId, PlatformActorId actor) => $"{Prefix}{slotId:N}-{actor.Value:N}";

    // False — never a throw — for any subject ref this convention did not produce: every consumer sees every
    // payment. The argument is a payment's PROVIDER ORDER REF, which carries a ":retry:<hex>" suffix on a retry,
    // so it is stripped through LiqPayAttemptReference, the class that owns that convention (#3737/#3819).
    public static bool TryParse(string orderId, out Guid slotId, out PlatformActorId actor)
    {
        var subjectRef = LiqPayAttemptReference.SubjectRefOf(orderId);
        var tail = subjectRef.StartsWith(Prefix, StringComparison.Ordinal) ? subjectRef.AsSpan(Prefix.Length) : default;

        if (tail.Length == 65 && tail[32] == '-'
            && Guid.TryParseExact(tail[..32], "N", out var slot)
            && Guid.TryParseExact(tail[33..], "N", out var actorId))
        {
            slotId = slot;
            actor = new PlatformActorId(actorId);
            return true;
        }

        slotId = default;
        actor = default;
        return false;
    }
}
