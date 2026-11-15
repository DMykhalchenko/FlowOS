// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// DEC-255 D21-S1 (#7432, board ActualSubst) — which of these classes still look for a replacement for a leader who cannot come: the newest request is awaited, or it was declined or lapsed and no one has
// been put in since. The same reading the host's «Потрібна заміна» item is opened and closed by (SubstitutionDeclined/Expired open it, SlotLeaderReplaced or a new request close it).
internal static class SubstitutionSeeking
{
    public static async Task<HashSet<ScheduleSlotId>> SlotIdsAsync(
        ISubstitutionRequestRepository? requests, TenantId tenant, IReadOnlyList<ScheduleSlot> slots, CancellationToken cancellationToken)
    {
        if (slots.Count == 0)
            return [];

        // The leader said she cannot come (#10431): the class looks for a replacement until the host puts someone in, which clears the mark.
        HashSet<ScheduleSlotId> seeking = [.. slots.Where(s => s.LeaderCannotComeAtUtc.HasValue).Select(s => s.Id)];
        if (requests is null)
            return seeking;

        var latest = await requests.GetLatestForSlotsAsync(tenant, [.. slots.Select(s => s.Id)], cancellationToken).ConfigureAwait(false);
        var byId = slots.ToDictionary(s => s.Id);
        seeking.UnionWith(latest.Where(r => IsSeeking(r, byId[r.SlotId])).Select(r => r.SlotId));
        return seeking;
    }

    private static bool IsSeeking(SubstitutionRequest request, ScheduleSlot slot) => request.Status switch
    {
        SubstitutionStatus.Pending => true,
        SubstitutionStatus.Declined or SubstitutionStatus.Expired => slot.LeaderReplacedAtUtc is not { } replaced || replaced < (request.DecidedAt ?? request.RequestedAt),
        _ => false,
    };
}
