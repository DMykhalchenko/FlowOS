// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Queries;

// #7464 (DEC-270, Q2) — the students a space's demand is counted over: linked account, status Active. Blocked, Inactive and erased are not students here.
public sealed class SpaceActiveLinkedStudents : ISpaceActiveLinkedStudents
{
    private const int PageSize = 200;

    private readonly IClientRepository _clients;

    public SpaceActiveLinkedStudents(IClientRepository clients) => _clients = clients;

    public async Task<IReadOnlyList<PlatformActorId>> ListAsync(TenantId space, CancellationToken cancellationToken)
    {
        var students = new List<PlatformActorId>();
        for (var skip = 0; ; skip += PageSize)
        {
            var page = await _clients.SearchAsync(space, null, skip, PageSize, cancellationToken).ConfigureAwait(false);
            students.AddRange(page
                .Where(c => c is { IsErased: false, LinkedActorId: not null, Status: ClientStatus.Active })
                .Select(c => c.LinkedActorId!.Value));

            if (page.Count < PageSize)
                return students;
        }
    }
}
