// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class TeacherOwnDisciplinesReader : ITeacherOwnDisciplinesReader
{
    private readonly IPractitionerProfileRepository _profiles;

    public TeacherOwnDisciplinesReader(IPractitionerProfileRepository profiles) => _profiles = profiles;

    public async Task<IReadOnlyList<string>> GetAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var profile = await _profiles.FindByActorAsync(actor, cancellationToken).ConfigureAwait(false);
        return profile is null ? [] : [.. profile.Disciplines.Where(d => !d.IsOwn).Select(d => d.Name)];
    }
}
