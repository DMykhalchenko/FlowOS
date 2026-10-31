// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

// What a teacher may read of a student's contact (DEC-153 pieces 2–3, refined by DEC-283): nothing unless the
// teacher holds an OPEN edge; then each channel the student has disclosed globally, minus the ones this
// edge's override switches off. A channel that is not shown is null — omitted, never «немає».
public sealed record TeacherVisibleContact(string? Phone, string? Email)
{
    public bool IsEmpty => Phone is null && Email is null;
}

// The read does NOT write the DEC-153 audit record: Relationships must not reference Compliance, so the
// caller records it (RecordPlatformContactDisclosureCommand) when — and only when — the result is not empty.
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

    public async Task<TeacherVisibleContact> HandleAsync(GetStudentContactForTeacherQuery query, CancellationToken cancellationToken)
    {
        var edge = await _edges.FindTeacherEdgeAsync(query.TeacherId, query.StudentId, cancellationToken).ConfigureAwait(false);
        if (edge is not { IsChannelOpen: true })
            return new TeacherVisibleContact(null, null);

        var profile = await _profiles.FindByActorAsync(query.StudentId, cancellationToken).ConfigureAwait(false);
        if (profile is null)
            return new TeacherVisibleContact(null, null);

        var phone = edge.CanSeeContact(TeacherContactDisclosureKind.Phone, profile.DisclosedTeacherPhone.HasValue)
            ? profile.DisclosedTeacherPhone?.Value
            : null;
        var email = edge.CanSeeContact(TeacherContactDisclosureKind.Email, profile.DisclosedTeacherEmail.HasValue)
            ? profile.DisclosedTeacherEmail?.Value
            : null;
        return new TeacherVisibleContact(phone, email);
    }
}
