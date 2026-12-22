// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Booking;

public sealed class UsableMembershipLookup
{
    private readonly GetUsableMembershipQueryHandler _usable;
    private readonly StudioTime _studioTime;
    private readonly ISlotFormatLookup _slotFormat;

    public UsableMembershipLookup(GetUsableMembershipQueryHandler usable, StudioTime studioTime, ISlotFormatLookup slotFormat)
    {
        _usable = usable;
        _studioTime = studioTime;
        _slotFormat = slotFormat;
    }

    /// <summary>
    /// The membership this client should draw on today for <paramref name="slotId"/>, or <c>null</c> for
    /// pay-per-class. The slot is REQUIRED (#6812): whether a membership may pay for it depends on whether
    /// it is an individual session, and a lookup that did not ask would offer a group-only membership for a
    /// one-to-one booking.
    /// </summary>
    public async Task<Guid?> FindForAsync(TenantId tenantId, Guid clientId, Guid slotId, CancellationToken cancellationToken) =>
        (await FindMembershipAsync(tenantId, clientId, slotId, cancellationToken).ConfigureAwait(false))?.Id;

    /// <summary>
    /// The same selection as <see cref="FindForAsync"/>, read for what is LEFT of it: the visits the membership would still hold after the class is taken,
    /// or unlimited. Null is the same answer as there — nothing to draw on, the person pays per class.
    /// </summary>
    public async Task<MembershipVisitsLeft?> FindVisitsLeftAfterAsync(TenantId tenantId, Guid clientId, Guid slotId, CancellationToken cancellationToken)
    {
        var membership = await FindMembershipAsync(tenantId, clientId, slotId, cancellationToken).ConfigureAwait(false);
        return membership is null ? null : new MembershipVisitsLeft(membership.IsUnlimited, Math.Max(0, membership.RemainingVisits - 1));
    }

    private async Task<MembershipDto?> FindMembershipAsync(TenantId tenantId, Guid clientId, Guid slotId, CancellationToken cancellationToken)
    {
        var areas = await _slotFormat.AreasAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);
        return await _usable
            .HandleAsync(
                new GetUsableMembershipQuery(
                    tenantId, new MembershipClientId(clientId), DateOnly.FromDateTime(_studioTime.Today), areas),
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// #6815/#7409 — true when this client holds a membership that would be usable today for some class, and none
    /// of them covers THIS slot's areas. It is the
    /// "why was my membership not offered" half of <see cref="FindForAsync"/>: the same two queries with the
    /// flag flipped, so the note a booking surface shows and the selection it makes cannot disagree.
    /// </summary>
    public async Task<bool> HoldsNonCoveringMembershipAsync(TenantId tenantId, Guid clientId, Guid slotId, CancellationToken cancellationToken)
    {
        var areas = await _slotFormat.AreasAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);

        var today = DateOnly.FromDateTime(_studioTime.Today);
        var client = new MembershipClientId(clientId);
        var covering = await _usable
            .HandleAsync(new GetUsableMembershipQuery(tenantId, client, today, areas), cancellationToken)
            .ConfigureAwait(false);
        if (covering is not null)
            return false;

        var anyUsable = await _usable
            .HandleAsync(new GetUsableMembershipQuery(tenantId, client, today, PlanScope.None), cancellationToken)
            .ConfigureAwait(false);
        return anyUsable is not null;
    }

    /// <summary>
    /// #10467 — the area the muted line of a non-covering plan names (<see cref="PlanScopePhrase.PrimaryArea"/>), or <see cref="PlanScope.None"/> when the client does not hold a usable
    /// non-covering plan for this class. The same answer as <see cref="HoldsNonCoveringMembershipAsync"/>, so the line and the selection cannot disagree.
    /// </summary>
    public async Task<PlanScope> NonCoveringAreaAsync(TenantId tenantId, Guid clientId, Guid slotId, CancellationToken cancellationToken)
    {
        if (!await HoldsNonCoveringMembershipAsync(tenantId, clientId, slotId, cancellationToken).ConfigureAwait(false))
            return PlanScope.None;

        var areas = await _slotFormat.AreasAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);
        return PlanScopePhrase.PrimaryArea(areas);
    }
}
