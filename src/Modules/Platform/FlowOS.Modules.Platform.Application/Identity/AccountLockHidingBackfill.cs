// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Hiding;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Hiding;

namespace FlowOS.Modules.Platform.Application.Identity;

// #10012 / DEC-139 §1 — an account an operator locked BEFORE the lock drove the hiding layer is locked on the account and
// public everywhere else. This mirrors it: for every operator-locked account whose hiding row does not hold the account lock,
// lock it (one SubjectHidingChanged at level Everywhere each). Idempotent — a second run finds nothing to do — so it is safe
// on every start. Who locked it is not on the account; the audit entry has it, but the hiding layer records only «an
// operator», so the unknown-operator sentinel stands in rather than guessing one.
public sealed class AccountLockHidingBackfill
{
    private readonly IAccountControlStore _accounts;
    private readonly ISubjectHidingStore _hiding;
    private readonly TimeProvider _clock;

    public AccountLockHidingBackfill(IAccountControlStore accounts, ISubjectHidingStore hiding, TimeProvider clock)
    {
        _accounts = accounts;
        _hiding = hiding;
        _clock = clock;
    }

    /// <summary>Returns how many accounts were mirrored.</summary>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var mirrored = 0;
        foreach (var accountId in await _accounts.OperatorLockedAccountIdsAsync(cancellationToken).ConfigureAwait(false))
        {
            var actorId = PlatformActorId.From(accountId);
            var hiding = await _hiding.FindAsync(actorId, cancellationToken).ConfigureAwait(false);
            if (hiding is null)
            {
                hiding = SubjectHiding.For(actorId);
                _hiding.Add(hiding);
            }

            if (hiding.IsAccountLocked)
                continue;

            hiding.LockAccount(OperatorAuditEntry.LegacyOperator, _clock.GetUtcNow());
            mirrored++;
        }

        if (mirrored > 0)
            await _hiding.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return mirrored;
    }
}
