// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;

namespace FlowOS.Modules.Relationships.Application.Commands;

// The account of the person who PRESSED the button was erased (a privacy request of kind account deletion). The rows stay — the person asked still has them in their history and an open one holds its place in the index — but
// they stop pointing at a person and carrying their words. Idempotent by construction: the second call finds no row of this requester, because the first replaced every id.
public sealed record AnonymiseContactRequestsCommand(PlatformActorId Requester);

public sealed class AnonymiseContactRequestsHandler
{
    private readonly IContactRequestRepository _requests;

    public AnonymiseContactRequestsHandler(IContactRequestRepository requests) => _requests = requests;

    public async Task<int> HandleAsync(AnonymiseContactRequestsCommand command, CancellationToken cancellationToken)
    {
        var rows = await _requests.GetTrackedForRequesterAsync(command.Requester, cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0)
            return 0;

        foreach (var row in rows)
            row.AnonymiseRequester();

        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return rows.Count;
    }
}
