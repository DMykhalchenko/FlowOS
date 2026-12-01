// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Web.Platform;

// The composition root joins what Platform may not: the student profile's name first, the practitioner profile's as the fallback — the order NameBook.PersonAsync uses
// for a chat head, so an owner has the name there that the operator reads here (owner 2026-11-03: one name in every place).
public sealed class StudioOwnerNameReader : IStudioOwnerNameReader
{
    private readonly IStudentProfileRepository _students;
    private readonly IPractitionerProfileRepository _practitioners;

    public StudioOwnerNameReader(IStudentProfileRepository students, IPractitionerProfileRepository practitioners)
    {
        _students = students;
        _practitioners = practitioners;
    }

    public async Task<string?> ReadAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        var student = await _students.FindByActorAsync(person, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(student?.DisplayName))
            return student.DisplayName;

        var practitioner = (await _practitioners.GetByActorIdsAsync([person], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        return practitioner?.DisplayName;
    }
}
