// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// #4953 — the teacher-space caller EstablishTeacherEdgeHandler/SeverTeacherEdgeHandler/
// GetStudentsForTeacherHandler have lacked since written. DEC-123 point 2: this is the NAMED EXCEPTION
// caller (a relationship formed outside any booking — referral, walk-in, cross-studio contact); the
// ORDINARY case is already wired via AddEventParticipantToClientBaseHandler on BookingConfirmed (#5160).
public interface ITeacherStudentEdgeClient
{
    Task EstablishAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken);

    Task SeverAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PlatformActorId>> GetStudentsAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    // #6306 (DEC-146 (item 5 is DEC-154's) rule 4) — the one check a teacher-plan enrolment composes before it may fire. Kept
    // here rather than duplicated: this client already owns every TeacherStudentEdge read the Web layer
    // needs, and EnrollmentClient (LearningPaths' own Web client) calls this one before EnrolAsync rather
    // than LearningPaths.Application referencing Relationships at all.
    Task<bool> HasOpenChannelAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken);
}
