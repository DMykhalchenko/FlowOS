// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed class GetPublicDemandHandler(IPublicDemandReader reader, IDisciplineTaxonomyReader taxonomy, TimeProvider clock)
{
    public Task<IReadOnlyList<PublicDemandGroup>> HandleAsync(CancellationToken cancellationToken) =>
        GroupAsync(null, cancellationToken);

    /// <summary>The groups that the requests made before <paramref name="requestedBefore"/> already formed: what tells a new group from an old one.</summary>
    public Task<IReadOnlyList<PublicDemandGroup>> HandleAsync(DateTimeOffset requestedBefore, CancellationToken cancellationToken) =>
        GroupAsync(requestedBefore, cancellationToken);

    private async Task<IReadOnlyList<PublicDemandGroup>> GroupAsync(DateTimeOffset? requestedBefore, CancellationToken cancellationToken)
    {
        // INV-PRIV-003: a confidential discipline is not counted at all, and a name the catalogue no longer has is not shown.
        var shown = taxonomy.GetAll().Where(e => !e.Confidential).Select(e => e.Name).ToHashSet(StringComparer.Ordinal);
        var rows = await reader.GetOpenAsync(clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return PublicDemand.Group([.. rows.Where(r => shown.Contains(r.Discipline) && (requestedBefore is not { } before || r.RequestedAtUtc < before))]);
    }
}
