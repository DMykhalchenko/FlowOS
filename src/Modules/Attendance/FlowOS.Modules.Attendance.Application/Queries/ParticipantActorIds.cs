// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

/// <summary>
/// #3145 — the platform-rooted participants of an occurrence, for the class-closed notification. Derived
/// in ONE place because both seal handlers ask it (the same reasoning as <see cref="SealedPresences"/>).
///
/// <para><b>Every role, every fulfilment — not just Present students.</b> The notification prompts a
/// participant to the closing form, and a participant the timeout recorded NotFulfilled is exactly who
/// most needs it: they can still self-attest (#3155). Host and teacher are prompted too — they confirm
/// their own presence there as well. A part with no subject holds no account to reach, so it is skipped
/// (a surrogate/unlinked subject, DEC-057).</para>
///
/// <para>The subject's opaque value IS the person's actor id (ADR-0016), so a <c>actor:&lt;id&gt;</c>
/// recipient reaches their own account — which is where <c>/me/close</c> lives.</para>
/// </summary>
internal static class ParticipantActorIds
{
    public static IReadOnlyList<Guid> Of(ActOccurrence occurrence) =>
        occurrence.Parts
            .Where(p => p.Subject is not null)
            .Select(p => p.Subject!.Value.Opaque)
            .Distinct()
            .ToList();

    public static IReadOnlyList<Guid> PresentOf(ActOccurrence occurrence) =>
        occurrence.Parts
            .Where(p => p.Subject is not null && p.Fulfilment == PartFulfilment.Present)
            .Select(p => p.Subject!.Value.Opaque)
            .Distinct()
            .ToList();
}
