// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Memberships.Application.Commands;

// Internal sweep — no public command, so it carries no actor.
public sealed record ExpireMembershipGiftsCommand(DateTimeOffset Now, int BatchSize = ExpireMembershipGiftsCommand.DefaultBatchSize)
{
    public const int DefaultBatchSize = 200;
}

/// <summary>
/// D52-X39 / DEC-426 item 4 (#11551) — stores the state Expired for every gift past its date that nobody activated. No membership is made; the money owed back to the buyer follows from the event this raises (Web). Such a gift already cannot be
/// activated before this runs (<c>MembershipGift.Activate</c> checks the date), so the sweep records what is already true.
/// </summary>
public sealed class ExpireMembershipGiftsHandler
{
    private readonly IMembershipGiftRepository _gifts;
    private readonly ILogger<ExpireMembershipGiftsHandler> _logger;

    public ExpireMembershipGiftsHandler(IMembershipGiftRepository gifts, ILogger<ExpireMembershipGiftsHandler> logger)
    {
        _gifts = gifts;
        _logger = logger;
    }

    // COMMITTED PER ROW: one trailing save would roll back every other lapsed gift along with the one that lost its race. Returns how many this call expired.
    public async Task<int> HandleAsync(ExpireMembershipGiftsCommand command, CancellationToken cancellationToken)
    {
        var due = await _gifts.GetIssuedPastDateAsync(command.Now, command.BatchSize, cancellationToken).ConfigureAwait(false);

        var expired = 0;
        foreach (var gift in due)
        {
            gift.Expire(command.Now);

            if (await _gifts.TrySaveConcurrentlyAsync(gift, cancellationToken).ConfigureAwait(false))
                expired++;
            else
                _logger.LogInformation("Membership gift {GiftId} was changed by another writer while the expiry sweep held it; left as it is.", gift.Id.Value);
        }

        return expired;
    }
}
