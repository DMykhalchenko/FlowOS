// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Довіра» (#6948, epic #6941) — the owner's own trust ledger as a private cell of the Teacher ring. It
// replaces the settings category «Довіра» (#2323): a settings tree holds things you change, and this is
// something you read. Self-only by construction — the actor id comes from the caller's claims, the client
// resolves the OWN-ledger path (IncludeOwnerView), and there is no tenant guard because a dependent teacher
// with no studio has a ledger too.
//
// No ledger yet ⇒ an empty list, which FeedPage renders as the opt-in empty state.
internal sealed class TrustLedgerFeedSource
{
    private readonly ITrustLedgerClient _ledger;
    private readonly IStringLocalizer<AdminResource> _localizer;

    public TrustLedgerFeedSource(ITrustLedgerClient ledger, IStringLocalizer<AdminResource> localizer)
    {
        _ledger = ledger;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetSummaryAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var ledger = await _ledger.GetOwnLedgerAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (ledger is null)
            return [];

        // #4030 — SignedSum, not Balance: the balance is floored at zero, so a ledger carrying debt would
        // read «Neutral» while every kept act moved nothing. Null on a DTO not built for its owner; falling
        // back to the floored balance then degrades to a never-Weakened reading instead of inventing one.
        var overall = TrustDirections.Of(ledger.SignedSum ?? ledger.Balance);
        var rows = new List<IEventFeedItem>
        {
            new TrustSummaryFeedItem(
                TrustSummaryFeedItem.OverallId,
                _localizer["TrustLedger.DirectionLabel"],
                Context: null,
                overall,
                DirectionWord(overall),
                ActsLabel(ledger.EntryCount)),
        };

        var breakdown = await _ledger.GetTrustByRoleAsync(actorId, cancellationToken).ConfigureAwait(false);
        foreach (var row in breakdown)
        {
            var direction = TrustDirections.Of(row.Trust);
            rows.Add(new TrustSummaryFeedItem(
                DeterministicId(row.Role.ToString(), row.EdgeKind?.ToString()),
                _localizer[$"TrustLedger.Role.{row.Role}"],
                row.EdgeKind is { } edge ? _localizer[$"TrustLedger.EdgeKind.{edge}"].Value : null,
                direction,
                DirectionWord(direction),
                ActsLabel(row.ActCount)));
        }

        return rows;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetHistoryAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var entries = await _ledger.GetOwnEntriesAsync(actorId, cancellationToken).ConfigureAwait(false);

        return [.. entries
            .Where(e => e.OccurredAt >= from && e.OccurredAt < to)
            .OrderByDescending(e => e.OccurredAt)
            .Select(e =>
            {
                var direction = TrustDirections.Of(e.EffectiveDelta);
                return (IEventFeedItem)new TrustActFeedItem(e, ActLabel(e.ActType), direction, DirectionWord(direction));
            })];
    }

    private string DirectionWord(TrustDirection direction) => _localizer[$"TrustLedger.Direction.{direction}"];

    private string ActsLabel(int count) => ProfileMetaFormatter.Plural(_localizer, "TrustLedger.Acts", count);

    // #4498 — a resource key per TrustActType member, so every act type is localized. A member added
    // without its key falls back to the humanised name (English-only) so a missed translation is visible.
    private string ActLabel(string actType)
    {
        var localized = _localizer[$"TrustLedger.ActType.{actType}"];
        return localized.ResourceNotFound
            ? System.Text.RegularExpressions.Regex.Replace(actType, "([A-Z])", " $1").Trim()
            : localized.Value;
    }

    // A feed row needs a stable id, and a breakdown row has none of its own — derive it from what makes the
    // row unique so a reload keeps the same row identity.
    private static Guid DeterministicId(string role, string? edgeKind)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"trust-summary:{role}:{edgeKind}"));
        return new Guid(hash.AsSpan(0, 16));
    }
}
