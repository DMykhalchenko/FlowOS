// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;

namespace FlowOS.Web.Memberships;

// The three figures of the «Абонементи» cell (board Memberships): how many memberships run, how many are about to run out, how many are paused. A
// membership past its term is none of them — it is over, whatever its stored status says (#8655).
public sealed record MembershipCounts(int Active, int Expiring, int Paused)
{
    // Far enough ahead to take every membership that has not lapsed: the window is over ValidUntil, and one that has not lapsed ends today or later.
    private const int HorizonYears = 20;

    public static MembershipCounts From(IReadOnlyList<TenantMembershipView> notLapsed, int expiring) => new(
        notLapsed.Count(m => !m.HasLapsed && m.Status == nameof(MembershipStatus.Active)),
        expiring,
        notLapsed.Count(m => !m.HasLapsed && m.Status == nameof(MembershipStatus.Suspended)));

    public static async Task<MembershipCounts> ReadAsync(
        IMembershipAdminClient client, TenantId tenantId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var running = await client.GetInWindowAsync(tenantId, now, now.AddYears(HorizonYears), cancellationToken).ConfigureAwait(false);
        var expiring = await client.GetExpiringAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return From(running, expiring.Count);
    }
}
