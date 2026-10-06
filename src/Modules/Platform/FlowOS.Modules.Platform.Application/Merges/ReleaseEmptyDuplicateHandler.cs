// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Modules.Platform.Application.Merges;

// #7005 / DEC-137 §4a. The case a merge cannot repair: the email-keyed account holds the Host role and the
// data, the phone-keyed duplicate is EMPTY, and §1 (the phone-keyed account survives) plus §5 (a Host role
// refuses) leave no merge to run. The duplicate gives up the number instead, so the real account can take
// it through change-phone. As in MergeAccountsHandler, emptiness is re-proved by the Web-layer caller
// (IEmptinessCalculator); what only this module's data can answer is that the duplicate holds no role.
// EmptinessProven is the caller's statement that IEmptinessCalculator answered «Порожній» for THIS account in
// the same request — not «Невідомо». The handler cannot re-prove it (no cross-module reads), so it refuses
// to run without the claim rather than assume it.
public sealed record ReleaseEmptyDuplicateCommand(
    OperatorContext Operator, Guid DuplicateAccountId, string Reason, bool EmptinessProven);

public sealed class ReleaseEmptyDuplicateHandler
{
    private readonly IAccountMergeStore _store;
    private readonly OperatorAuditTrail _audit;

    public ReleaseEmptyDuplicateHandler(IAccountMergeStore store, OperatorAuditTrail audit)
    {
        _store = store;
        _audit = audit;
    }

    public async Task HandleAsync(ReleaseEmptyDuplicateCommand command, CancellationToken cancellationToken)
    {
        var reason = command.Reason.Trim();
        if (reason.Length < AccountControlRules.MinReasonLength)
            throw new InvalidOperationException("identity_repair.reason_required");

        if (!command.EmptinessProven)
            throw new InvalidOperationException("identity_repair.emptiness_not_proven");

        if (await _store.HasMergeInProgressAsync(command.DuplicateAccountId, command.DuplicateAccountId, cancellationToken)
                .ConfigureAwait(false))
        {
            throw new InvalidOperationException("identity_repair.merge_in_progress");
        }

        var duplicate = await _store.FindAsync(command.DuplicateAccountId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("identity_repair.not_a_pair");

        if (duplicate.IsKeysReleased)
            throw new InvalidOperationException("identity_repair.already_released");

        if (duplicate.IsRetiredByMerge)
            throw new InvalidOperationException("identity_repair.already_merged");

        if (await _store.HasPrivilegedRoleAsync(command.DuplicateAccountId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("identity_repair.role_conflict");

        var releaseId = Guid.NewGuid();
        duplicate.ReleaseKeys(releaseId);

        // #7009 — a merge MOVES the retired account's external logins to the survivor; a release has no
        // survivor, so it DELETES them. ReleaseKeys frees the phone key, but an AspNetUserLogins row left
        // pointing at this tombstone keeps its (LoginProvider, ProviderKey) occupied, so the real account
        // cannot link the same Google/Facebook identity (unique index). The platform Telegram binding needs
        // no handling here: TelegramBindingEmptinessProbe counts ANY binding row (active or revoked) as
        // data, so an account that holds one never proves «Порожній» and this handler never runs on it.
        await _store.DeleteExternalLoginsAsync(command.DuplicateAccountId, cancellationToken).ConfigureAwait(false);

        _audit.StageChange(
            command.Operator, OperatorAuditActions.UsersReleaseKeys, OperatorAuditSubjectKind.User,
            command.DuplicateAccountId, null, $"{reason} (release: {releaseId})");

        await _store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
