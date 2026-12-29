// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Scheduling;

/// <summary>The page of one leader of the space (#13737, D52-K31, boards LeaderCard / LeaderCardInstructor).</summary>
public interface ILeaderCardClient
{
    /// <summary>Null when the space has no such leader: another space's, an archived one, or none at all.</summary>
    Task<LeaderCardDto?> GetAsync(TenantId tenantId, Guid leaderId, CancellationToken cancellationToken);
}

/// <param name="Schedule">The classes from Monday of this week on, earliest first.</param>
/// <param name="Led">The closed classes of this month and the two before it, newest first.</param>
/// <param name="ProfileSlug">The leader's public page, when they have an account and the page answers.</param>
/// <param name="CollaborationSinceUtc">When the live collaboration with the space began.</param>
public sealed record LeaderCardDto(
    StudioLeaderDto Leader,
    string SpaceName,
    IReadOnlyList<LeaderCardClass> Schedule,
    IReadOnlyList<LeaderCardClass> Led,
    string? ProfileSlug,
    DateTimeOffset? CollaborationSinceUtc);

/// <param name="Came">How many came; null until the class is closed.</param>
public sealed record LeaderCardClass(Guid SlotId, DateTimeOffset StartUtc, string Title, string? Hall, int? Capacity, int Booked, int? Came);
