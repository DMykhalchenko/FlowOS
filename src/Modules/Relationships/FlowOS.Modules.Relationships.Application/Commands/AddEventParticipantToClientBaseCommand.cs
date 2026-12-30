// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Commands;

// #1409 / DEC-032 / RES-009 — CRM ownership for no-studio (street/outdoor) events.
//
// When a practitioner hosts an event that has NO studio tenant (outdoor, street session,
// pop-up), participants must NOT be written to any tenant-scoped CRM.Client.
//
// INV-REL-002: for a no-studio event the only authoritative record is the practitioner's
// platform-scoped portable ClientBase — the teacher→student edge in the Relationships
// module. This command is the single entry-point for that path.
//
// The CRM isolation invariant is structural: this command depends only on the
// Relationships module (IPlatformOwned; no TenantId). It cannot write to CRM.Client by
// construction. Tests prove the boundary by asserting that only Relationships aggregates
// are mutated.
public sealed record AddEventParticipantToClientBaseCommand(
    PlatformActorId TeacherId,
    PlatformActorId ParticipantActorId,
    string ParticipantDisplayName);

public sealed class AddEventParticipantToClientBaseHandler
{
    private readonly IStudentProfileRepository _profiles;
    private readonly IEdgeRepository _edges;

    public AddEventParticipantToClientBaseHandler(
        IStudentProfileRepository profiles,
        IEdgeRepository edges)
    {
        _profiles = profiles;
        _edges = edges;
    }

    public async Task<StudentProfileDto> HandleAsync(
        AddEventParticipantToClientBaseCommand command,
        CancellationToken cancellationToken)
    {
        // 1 — provision the participant's student facet (idempotent)
        var profile = await _profiles
            .FindByActorAsync(command.ParticipantActorId, cancellationToken)
            .ConfigureAwait(false);

        if (profile is null)
        {
            profile = StudentProfile.Provision(command.ParticipantActorId, command.ParticipantDisplayName);
            await _profiles.AddAsync(profile, cancellationToken).ConfigureAwait(false);
            await _profiles.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        // #13848 — the owner of a class may be booked into it (the booking guard refuses the instructor, who can be another person): nobody is their own student.
        if (command.TeacherId == command.ParticipantActorId)
            return StudentProfileDto.From(profile);

        // 2 — establish the teacher→participant edge (the portable ClientBase entry, idempotent)
        var existing = await _edges
            .FindTeacherEdgeAsync(command.TeacherId, command.ParticipantActorId, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            var edge = TeacherStudentEdge.Open(command.TeacherId, command.ParticipantActorId);
            await _edges.AddTeacherEdgeAsync(edge, cancellationToken).ConfigureAwait(false);
            await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return StudentProfileDto.From(profile);
    }
}
