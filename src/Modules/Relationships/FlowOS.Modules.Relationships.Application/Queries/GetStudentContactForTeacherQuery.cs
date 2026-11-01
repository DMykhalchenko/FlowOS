// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

// What a teacher MAY see of a student's contact (DEC-153 pieces 2–3, DEC-283, DEC-391): nothing unless the teacher holds an
// OPEN edge; then each channel the student shares, minus the ones this edge's override switches off. It answers with
// PERMISSIONS, not values: the value is the account's own phone / e-mail, which Relationships cannot read, so the caller
// resolves it — and only for a channel allowed here. A channel not allowed is omitted by the caller, never «немає».
public sealed record TeacherContactPermission(bool Phone, bool Email)
{
    public bool IsEmpty => !Phone && !Email;
}

// The read does NOT write the DEC-153 audit record: Relationships must not reference Compliance, so the caller records it
// (RecordPlatformContactDisclosureCommand) when — and only when — a contact is actually returned.
public sealed record GetStudentContactForTeacherQuery(PlatformActorId TeacherId, PlatformActorId StudentId);

public sealed class GetStudentContactForTeacherHandler
{
    private readonly IEdgeRepository _edges;
    private readonly IStudentProfileRepository _profiles;

    public GetStudentContactForTeacherHandler(IEdgeRepository edges, IStudentProfileRepository profiles)
    {
        _edges = edges;
        _profiles = profiles;
    }

    public async Task<TeacherContactPermission> HandleAsync(GetStudentContactForTeacherQuery query, CancellationToken cancellationToken)
    {
        var edge = await _edges.FindTeacherEdgeAsync(query.TeacherId, query.StudentId, cancellationToken).ConfigureAwait(false);
        if (edge is not { IsChannelOpen: true })
            return new TeacherContactPermission(false, false);

        var profile = await _profiles.FindByActorAsync(query.StudentId, cancellationToken).ConfigureAwait(false);
        if (profile is null)
            return new TeacherContactPermission(false, false);

        return new TeacherContactPermission(
            edge.CanSeeContact(TeacherContactDisclosureKind.Phone, profile.ShareContactPhone),
            edge.CanSeeContact(TeacherContactDisclosureKind.Email, profile.ShareContactEmail));
    }
}
