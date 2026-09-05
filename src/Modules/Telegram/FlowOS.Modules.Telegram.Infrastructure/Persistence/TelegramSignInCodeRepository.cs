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

    // No expiry or consumed filter in the QUERY, on purpose. Those are the aggregate's refusals, and it
    // distinguishes them — expired, already used, not yet resolved, wrong session are four different
    // states with four different messages to the person waiting on the page. Filtering them out here
    // would collapse all four into "unknown code", which is both less useful and, for the wrong-session
    // case, actively wrong: that one is the hijack this door is built against, and it must be
    // observable rather than silently indistinguishable from a typo.
    public Task<TelegramSignInCode?> FindByCodeAsync(string code, CancellationToken cancellationToken)
        => _db.TelegramSignInCodes.FirstOrDefaultAsync(c => c.Code == code, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
