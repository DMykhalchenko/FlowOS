// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

public sealed class PhoneVerificationCodeRepository : IPhoneVerificationCodeRepository
{
    private readonly PlatformDbContext _context;
    public PhoneVerificationCodeRepository(PlatformDbContext context) => _context = context;

    public async Task AddAsync(PhoneVerificationCode code, CancellationToken cancellationToken) =>
        await _context.PhoneVerificationCodes.AddAsync(code, cancellationToken).ConfigureAwait(false);

    // #5297 — ThenByDescending(Id) makes a CreatedAtUtc tie DETERMINISTIC, not correct: Id is a random
    // Guid, not sequential, so it cannot say which of two tied rows was actually issued later, only make
    // repeated identical queries agree with each other instead of depending on whatever order Postgres
    // happens to return. A caller that can legitimately issue two codes for the same phone in rapid
    // succession (recovery's Telegram-then-SMS fallback, AccountEndpoints.HandleForgotPasswordPhone) can
    // land both within the same instant — the actual fix for THAT is closing off the issuance in the
    // first place (IsConfigured checked before minting, same file); this tiebreaker is the cheap backstop
    // for the residual case (a genuine send failure, not merely an unconfigured bot) where a tie is
    // vanishingly unlikely but was previously unbounded rather than merely rare.
    public Task<PhoneVerificationCode?> FindLatestAsync(
        AccountPhoneKey phone, PhoneOtpPurpose purpose, CancellationToken cancellationToken) =>
        _context.PhoneVerificationCodes
            .Where(c => c.Phone == phone && c.Purpose == purpose)
            .OrderByDescending(c => c.CreatedAtUtc)
            .ThenByDescending(c => c.Id)
            .FirstOrDefaultAsync(cancellationToken);

    // #8829 — the loser of a race on one code row is refused by its row version. Only the rejected entities are detached (this context
    // is the whole identity store and a request may hold a user it still needs), so the retry reads the winner's count.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            foreach (var entry in ex.Entries)
                entry.State = EntityState.Detached;

            throw new InvalidOperationException(PhoneOtpConflict.Code);
        }
    }
}
