// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

// D52-V1 (#11042) — what a SPACE may see of a student's contact: each channel the student shares with spaces. A space holds no edge, so there is none to read; the right
// to ask at all (the viewer owns or administers the tenant, and the person is a linked client of it) is the caller's to prove — Relationships knows no tenant. Like the
// teacher's, it answers with PERMISSIONS, not values: the value is the account's, and a channel not allowed is omitted by the caller, never «немає».
// A person with no student profile has nothing stored to withdraw, so the space reads as it did before the switch existed (the record's own phone, DEC-032).
public sealed record SpaceContactPermission(bool Phone, bool Email)
{
    public bool IsEmpty => !Phone && !Email;
}

public sealed record GetStudentContactForSpaceQuery(PlatformActorId StudentId);

public sealed class GetStudentContactForSpaceHandler
{
    private readonly IStudentProfileRepository _profiles;

    public GetStudentContactForSpaceHandler(IStudentProfileRepository profiles) => _profiles = profiles;

    public async Task<SpaceContactPermission> HandleAsync(GetStudentContactForSpaceQuery query, CancellationToken cancellationToken)
    {
        var profile = await _profiles.FindByActorAsync(query.StudentId, cancellationToken).ConfigureAwait(false);
        return profile is null
            ? new SpaceContactPermission(true, false)
            : new SpaceContactPermission(profile.ShareContactPhoneWithSpaces, profile.ShareContactEmailWithSpaces);
    }
}
