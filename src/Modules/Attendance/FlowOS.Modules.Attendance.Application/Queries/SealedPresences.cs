// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

/// <summary>
/// Who a sealed occurrence charges — derived in ONE place because two handlers ask it (#3120).
///
/// <para>The host seal and the DEC-059 timeout seal must agree exactly on which parts draw a visit. A
/// copy in each would be two rules that look like one, and the drift would be invisible from either
/// side: a class charged twice over, or a class charged only when a host happened to press the button.
/// That is the shape this issue exists to close, so it is not repeated inside the fix.</para>
///
/// <para><b>Students only, Present only.</b> A host or teacher part is someone RUNNING the class, not
/// attending it — #2523's rule that you cannot attend the thing you are running, applied to money. A
/// part left <c>Pending</c> at the timeout seal has already been resolved to <c>NotFulfilled</c> by
/// <c>ResolvePendingPartsAsNotFulfilled</c>, so nobody is charged on the strength of silence.</para>
///
/// <para>A part with no subject cannot be charged and is skipped rather than guessed at: unlinked
/// clients (DEC-057) hold no part at all, and #3120 surfaces them as explicitly not-consumed rather
/// than letting them look like nobody booked.</para>
/// </summary>
internal static class SealedPresences
{
    public static IReadOnlyList<SealedPresence> Of(ActOccurrence occurrence) =>
        occurrence.Parts
            .Where(p => p.Role == ActRole.Student
                     && p.Fulfilment == PartFulfilment.Present
                     && p.Subject is not null)
            .Select(p => new SealedPresence(p.Id.Value, p.Subject!.Value, p.MembershipId))
            .ToList();
}
