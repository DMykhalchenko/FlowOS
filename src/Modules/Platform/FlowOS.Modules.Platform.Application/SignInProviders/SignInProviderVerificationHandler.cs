// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.SignInProviders;

namespace FlowOS.Modules.Platform.Application.SignInProviders;

// DEC-321 — «Позначити перевіреним» and its withdrawal. The audit entry is staged in the same unit of work as
// the flag, so a flag change that is not audited does not happen; the reason is the entry's and the row's.
public sealed class SignInProviderVerificationHandler
{
    private readonly ISignInProviderVerificationStore _store;
    private readonly OperatorAuditTrail _audit;
    private readonly TimeProvider _clock;

    public SignInProviderVerificationHandler(ISignInProviderVerificationStore store, OperatorAuditTrail audit, TimeProvider clock)
    {
        _store = store;
        _audit = audit;
        _clock = clock;
    }

    public async Task MarkVerifiedAsync(MarkSignInProviderVerifiedCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var existing = await _store.FindAsync(command.Provider, cancellationToken).ConfigureAwait(false);
        string reason;
        if (existing is null)
        {
            var created = SignInProviderVerification.Verify(command.Provider, command.Reason, now);
            _store.Add(created);
            reason = created.Reason;
        }
        else
        {
            existing.MarkVerified(command.Reason, now);
            reason = existing.Reason;
        }

        Stage(command.Operator, OperatorAuditActions.SignInProviderVerify, command.Provider, reason,
            OperatorAuditFields.False, OperatorAuditFields.True);
        await _store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task WithdrawAsync(WithdrawSignInProviderVerificationCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var existing = await _store.FindAsync(command.Provider, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            existing = SignInProviderVerification.Withdrawn(command.Provider, command.Reason, now);
            _store.Add(existing);
        }
        else
        {
            existing.Withdraw(command.Reason, now);
        }

        Stage(command.Operator, OperatorAuditActions.SignInProviderWithdraw, command.Provider, existing.Reason,
            OperatorAuditFields.True, OperatorAuditFields.False);
        await _store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private void Stage(OperatorContext @operator, string action, SignInProviderKind provider, string reason, string before, string after) =>
        _audit.StageChange(@operator, action, OperatorAuditSubjectKind.SignInProvider, SignInProviderSubjects.IdOf(provider), null, reason,
            [new(OperatorAuditFields.SignInProviderVerified, before, after)]);
}
