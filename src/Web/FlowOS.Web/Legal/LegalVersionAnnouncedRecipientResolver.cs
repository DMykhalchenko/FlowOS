// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Web.Booking;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Legal;

/// <summary>
/// DEC-324 (D38-L2) — who is told that a newer version of a legal document is announced: a real account with a confirmed e-mail address that agreed to
/// the version in force (<see cref="IPlatformConsentStanding"/>: the edition at sign-up, or a booking's consent record). A person who is already asked again
/// at their next booking has not agreed to the version this one would replace, so a letter «the one you agreed to stays in force» would say what is not true.
/// Platform-only, operator-locked, internal, merged-away and key-released accounts are never told, as for a release note.
/// </summary>
public interface ILegalVersionAnnouncedRecipientResolver
{
    Task<IReadOnlyList<PlatformActorId>> ResolveAsync(DateTimeOffset announcedAt, CancellationToken cancellationToken);
}

internal sealed class LegalVersionAnnouncedRecipientResolver : ILegalVersionAnnouncedRecipientResolver
{
    private readonly PlatformDbContext _db;
    private readonly IPlatformConsentStanding _standing;

    public LegalVersionAnnouncedRecipientResolver(PlatformDbContext db, IPlatformConsentStanding standing)
    {
        _db = db;
        _standing = standing;
    }

    public async Task<IReadOnlyList<PlatformActorId>> ResolveAsync(DateTimeOffset announcedAt, CancellationToken cancellationToken)
    {
        // An account created after the announcement agreed to the version in force a moment ago and is told by the page itself.
        var candidates = await _db.Users
            .AsNoTracking()
            .Where(u => u.OperatorLockKind == null && u.InternalAccountReason == null && u.RetiredByMergeId == null && u.KeysReleasedByActionId == null)
            .Where(u => u.EmailConfirmed && u.Email != null && (u.CreatedAtUtc == null || u.CreatedAtUtc < announcedAt))
            .OrderBy(u => u.Id)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var recipients = new List<PlatformActorId>(candidates.Count);
        foreach (var id in candidates)
        {
            var person = new PlatformActorId(id);
            if (!await _standing.AsksAgainAsync(person, cancellationToken).ConfigureAwait(false))
                recipients.Add(person);
        }

        return recipients;
    }
}
