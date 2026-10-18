// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.LearningPaths.Domain.ValueObjects;

// DEC-146 (item 5 is DEC-154's) — the Booking.BookingSubject shape (DEC-119). A CRM ClientId and a PlatformActorId share one
// Guid column, so a Guid alone never identifies a subject: every read matches Kind AND Id (ADR-0019).
// The client id stays a bare Guid, as it always was here — this module must not reference CRM.
public readonly record struct EnrollmentSubject(EnrollmentSubjectKind Kind, Guid Id)
{
    public static EnrollmentSubject OfClient(Guid clientId) => new(EnrollmentSubjectKind.Client, clientId);

    public static EnrollmentSubject OfActor(PlatformActorId actorId) => new(EnrollmentSubjectKind.PlatformActor, actorId.Value);

    public Guid AsClientId() => Kind == EnrollmentSubjectKind.Client
        ? Id
        : throw new InvalidOperationException("enrollment.client_id_not_applicable_for_platform_subject");

    // The only subject kind each owner kind accepts (DEC-146 rule 2): a studio plan enrols its CRM
    // clients, a teacher plan enrols platform actors.
    public static EnrollmentSubjectKind KindFor(PlanOwnerKind ownerKind) => ownerKind switch
    {
        PlanOwnerKind.Studio => EnrollmentSubjectKind.Client,
        PlanOwnerKind.Practitioner => EnrollmentSubjectKind.PlatformActor,
        _ => throw new ArgumentOutOfRangeException(nameof(ownerKind), ownerKind, null),
    };
}
