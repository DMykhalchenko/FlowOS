// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Platform;

/// <summary>One person to tell about a release, and the window audiences they matched — the latter decides
/// their deep link (a single audience gets a <c>?for=</c> filter, several get the unfiltered page).</summary>
internal readonly record struct ReleaseAudienceRecipient(PlatformActorId ActorId, IReadOnlyList<string> MatchedAudiences);

/// <summary>
/// #6976 — resolves everyone who should be told about a published release window: every real account whose
/// release audience (<see cref="ReleaseAudienceMapping"/>) intersects the window's audiences. Platform-only,
/// operator-locked, internal and merged-away accounts are excluded.
/// </summary>
internal interface IReleaseAudienceRecipientResolver
{
    // May be empty — a window addressed only to an audience nobody is in has nobody to tell, which the
    // caller handles rather than a failure to raise.
    Task<IReadOnlyList<ReleaseAudienceRecipient>> ResolveAsync(
        IReadOnlyCollection<string> windowAudiences, CancellationToken cancellationToken);
}

internal sealed class IdentityReleaseAudienceRecipientResolver : IReleaseAudienceRecipientResolver
{
    private readonly PlatformDbContext _db;

    public IdentityReleaseAudienceRecipientResolver(PlatformDbContext db) => _db = db;

    public async Task<IReadOnlyList<ReleaseAudienceRecipient>> ResolveAsync(
        IReadOnlyCollection<string> windowAudiences, CancellationToken cancellationToken)
    {
        var windowSet = windowAudiences as IReadOnlySet<string> ?? windowAudiences.ToHashSet(StringComparer.Ordinal);
        if (windowSet.Count == 0)
            return [];

        // Cross-module rule: only a Web class reads Identity (see IdentityPlatformAdminResolver, #3142). ONE
        // query over AspNetUserRoles with the role names folded in per user, not GetRolesAsync per account —
        // the roster can be the whole user base, so a per-user round trip is the wrong shape. The three
        // exclusions are account STATES, not roles: an operator-locked (#5976), internal (#5423) or
        // merged-away (#5975/DEC-137) account is never a release-note recipient.
        var rows = await _db.Users
            .AsNoTracking()
            .Where(u => u.OperatorLockKind == null && u.InternalAccountReason == null && u.RetiredByMergeId == null && u.KeysReleasedByActionId == null)
            .Select(u => new
            {
                u.Id,
                RoleNames = _db.UserRoles
                    .Where(ur => ur.UserId == u.Id)
                    .Join(_db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                    .ToList(),
            })
            .AsSingleQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var recipients = new List<ReleaseAudienceRecipient>();
        foreach (var row in rows)
        {
            var roles = row.RoleNames.Where(n => n is not null).Select(n => n!).ToArray();
            var matched = ReleaseAudienceMapping.AudiencesFor(roles)
                .Where(windowSet.Contains)
                .OrderBy(a => a, StringComparer.Ordinal)
                .ToArray();
            if (matched.Length == 0)
                continue;

            recipients.Add(new ReleaseAudienceRecipient(new PlatformActorId(row.Id), matched));
        }

        // Stable across replays — the same event notifies the same people in the same order.
        return recipients.OrderBy(r => r.ActorId.Value).ToList();
    }
}
