// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence;

internal sealed class TelegramSignInCodeRepository : ITelegramSignInCodeRepository
{
    private readonly TelegramDbContext _db;

    public TelegramSignInCodeRepository(TelegramDbContext db) => _db = db;

    public async Task AddAsync(TelegramSignInCode code, CancellationToken cancellationToken)
        => await _db.TelegramSignInCodes.AddAsync(code, cancellationToken).ConfigureAwait(false);

    // No expiry or consumed filter in the QUERY, on purpose — but WHICH refusals get spoken out loud is
    // decided per side, not here, and the two sides answer differently.
    //
    // To the BOT, all of them collapse into one message. PlatformTelegramReplies.LinkNotUsable already
    // states that rule for the verification codes and the reason holds identically here: anyone can send
    // `/start si_<guess>`, and telling unknown apart from expired tells an unknown sender whether a code
    // EXISTS.
    //
    // To the BROWSER holding the session secret, they are four different states worth four different
    // answers — and one of them especially: wrong-session is the hijack this door is built against, and
    // for the legitimate browser it must be observable rather than indistinguishable from a typo.
    //
    // A WHERE clause here would take that choice away from both callers and hand it to a query, which is
    // why the filtering lives in the aggregate's refusals and not in this method.
    public Task<TelegramSignInCode?> FindByCodeAsync(string code, CancellationToken cancellationToken)
        => _db.TelegramSignInCodes.FirstOrDefaultAsync(c => c.Code == code, cancellationToken);

    public Task<int> CountIssuedAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
        => _db.TelegramSignInCodes.CountAsync(c => c.CreatedAtUtc >= fromUtc && c.CreatedAtUtc <= toUtc, cancellationToken);

    public Task<TelegramSignInCode?> FindClaimedUnresolvedAsync(long telegramUserId, CancellationToken cancellationToken)
        => _db.TelegramSignInCodes
            .Where(c => c.ClaimedTelegramUserId == telegramUserId
                        && c.ResolvedAtUtc == null
                        && c.ConsumedAtUtc == null)
            .OrderByDescending(c => c.ClaimedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
