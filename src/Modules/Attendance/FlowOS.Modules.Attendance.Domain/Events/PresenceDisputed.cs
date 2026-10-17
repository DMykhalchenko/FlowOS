// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

/// #3088 — a host overrode what a participant said about their own body.
///
/// <para>The host IS the arbiter, and arbitration is legitimate: a person may be mistaken, or dishonest,
/// and someone has to settle it before the act can be sealed. What is not legitimate is doing it
/// SILENTLY. Overwriting a person's own account of whether they were somewhere, with no trace that they
/// ever said otherwise, is the shape this platform exists to refuse (Article II — a person is not owned by
/// a studio).</para>
///
/// <para>So the override is allowed and the disagreement is recorded. Both readings survive:
/// <c>SelfAttestedAt</c> keeps the fact that the participant spoke, <c>RecordedBy</c> names the host who
/// ruled, and this event carries what each of them said.</para>
///
/// <para>Raised ONLY on contradiction. A host confirming what the participant already claimed is
/// corroboration, not a dispute, and inflating that into a dispute would make the signal worthless
/// exactly when someone comes looking for real ones.</para>
public sealed record PresenceDisputed(
    ActOccurrenceId OccurrenceId,
    TenantId? TenantId,
    ActRole Role,
    TrustSubjectRef Subject,
    TrustSubjectRef Host,
    PartFulfilment SelfAttested,
    PartFulfilment HostRuled,
    DateTimeOffset OccurredAtUtc);
