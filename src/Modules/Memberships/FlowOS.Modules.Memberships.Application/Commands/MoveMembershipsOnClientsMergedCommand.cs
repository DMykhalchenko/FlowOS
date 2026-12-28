// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

public sealed record MoveMembershipsOnClientsMergedCommand(TenantId TenantId, MembershipClientId SurvivorClientId, MembershipClientId RetiredClientId);

public sealed record MoveMembershipsOnClientsMergedResult(int Memberships, int Purchases);

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: every membership AND every purchase of the retired
// client moves onto the survivor (nothing about a membership but its owner changes, and no unique index on a client exists to
// conflict). Re-runnable: it reads the retired client's rows fresh, so a redelivery finds nothing left.
public sealed class MoveMembershipsOnClientsMergedHandler
{
    private readonly IMembershipRepository _memberships;
    private readonly IMembershipPurchaseRepository _purchases;
    private readonly TimeProvider _clock;

    public MoveMembershipsOnClientsMergedHandler(IMembershipRepository memberships, IMembershipPurchaseRepository purchases, TimeProvider clock)
    {
        _memberships = memberships;
        _purchases = purchases;
        _clock = clock;
    }

    public async Task<MoveMembershipsOnClientsMergedResult> HandleAsync(MoveMembershipsOnClientsMergedCommand command, CancellationToken cancellationToken)
    {
        IReadOnlyList<Membership> memberships =
        [
            .. await _memberships.GetByClientAsync(command.TenantId, command.RetiredClientId, 0, int.MaxValue, cancellationToken).ConfigureAwait(false),
            .. await _memberships.GetSharedWithClientAsync(command.TenantId, command.RetiredClientId, cancellationToken).ConfigureAwait(false),
        ];
        var purchases = await _purchases.FindAllByClientAsync(command.TenantId, command.RetiredClientId, cancellationToken).ConfigureAwait(false);
        if (memberships.Count == 0 && purchases.Count == 0)
            return new MoveMembershipsOnClientsMergedResult(0, 0);

        var now = _clock.GetUtcNow();
        foreach (var membership in memberships)
            membership.ReplaceClient(command.RetiredClientId, command.SurvivorClientId, now);
        foreach (var purchase in purchases)
            purchase.MoveToClient(command.SurvivorClientId);

        // One save per repository: the two aggregates live in one DbContext, so either call commits both.
        await _memberships.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new MoveMembershipsOnClientsMergedResult(memberships.Count, purchases.Count);
    }
}
