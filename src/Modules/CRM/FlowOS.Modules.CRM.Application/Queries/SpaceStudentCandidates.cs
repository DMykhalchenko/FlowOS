// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Queries;

// #9400 (board NewChat) — the students a space may write to: its linked CRM clients (the same rule as TenantWriteBasis: not blocked, not erased).
// A client with no linked account has no one to write to and is not listed (D24-K3).
public sealed class SpaceStudentCandidates : ISpaceWriteCandidates
{
    private const int PageSize = 200;

    private readonly IClientRepository _clients;

    public SpaceStudentCandidates(IClientRepository clients) => _clients = clients;

    public async Task<IReadOnlyList<SpaceWriteCandidate>> ListAsync(TenantId space, CancellationToken cancellationToken)
    {
        var candidates = new List<SpaceWriteCandidate>();
        for (var skip = 0; ; skip += PageSize)
        {
            var page = await _clients.SearchAsync(space, null, skip, PageSize, cancellationToken).ConfigureAwait(false);
            candidates.AddRange(page
                .Where(c => c is { IsErased: false, LinkedActorId: not null } && c.Status != ClientStatus.Blocked)
                .Select(c => new SpaceWriteCandidate(c.LinkedActorId!.Value, SpaceWriteCandidateKind.Student, $"{c.FirstName} {c.LastName}".Trim(), c.Email)));

            if (page.Count < PageSize)
                return candidates;
        }
    }
}
