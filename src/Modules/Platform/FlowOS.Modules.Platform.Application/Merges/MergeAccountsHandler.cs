// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Merges;

namespace FlowOS.Modules.Platform.Application.Merges;

// #5975, action A / DEC-137. What THIS handler enforces is what only the Platform module's own data can
// answer: the role/tenant-owner conflict and whether a merge on this pair is already running. The
// caller (Web-layer UsersAdminClient) has already re-proved emptiness (IEmptinessCalculator) and the
// practitioner-profile conflict (IPractitionerProfileConflictProbe) — both cross-module reads composed in
// the Web layer, same split ADR-0014 already draws for every other /platform client.
public sealed class MergeAccountsHandler
{
    private readonly IAccountMergeStore _store;
    private readonly OperatorAuditTrail _audit;

    public MergeAccountsHandler(IAccountMergeStore store, OperatorAuditTrail audit)
    {
        _store = store;
        _audit = audit;
    }

    public async Task<MergeAccountsResult> HandleAsync(MergeAccountsCommand command, CancellationToken cancellationToken)
    {
        var reason = command.Reason.Trim();
        if (reason.Length < AccountControlRules.MinReasonLength)
            throw new InvalidOperationException("identity_repair.reason_required");

        if (command.SurvivorAccountId == command.RetiredAccountId)
            throw new InvalidOperationException("identity_repair.not_a_pair");

        if (await _store.HasMergeInProgressAsync(command.SurvivorAccountId, command.RetiredAccountId, cancellationToken)
                .ConfigureAwait(false))
        {
            throw new InvalidOperationException("identity_repair.merge_in_progress");
        }

        if (await _store.HasPrivilegedRoleConflictAsync(command.SurvivorAccountId, command.RetiredAccountId, cancellationToken)
                .ConfigureAwait(false))
        {
            throw new InvalidOperationException("identity_repair.role_conflict");
        }

        var survivor = await FindAsync(command.SurvivorAccountId, cancellationToken).ConfigureAwait(false);
        var retired = await FindAsync(command.RetiredAccountId, cancellationToken).ConfigureAwait(false);

        // #6113 — HasMergeInProgressAsync above only excludes a pair with a running merge, not a
        // COMPLETED one: a retired account can still surface in the duplicate-phone report, and a
        // re-submit (accidental double-click, or an operator retrying after an unrelated failure) would
        // otherwise create a SECOND AccountMerge
        // and raise a second PlatformAccountsMerged for the same pair. retired.IsRetiredByMerge is the
        // same idempotency flag RetireForMerge itself checks — reusing it here refuses the retry before
        // any new state is created, rather than relying on RetireForMerge's own no-op to mask it.
        if (retired.IsRetiredByMerge || retired.IsKeysReleased)
            throw new InvalidOperationException("identity_repair.already_merged");

        // #7013 — the survivor receives the retired account's logins and email, so one whose keys were
        // released (disabled, empty) or that was itself retired by a merge would be handed them with no way
        // to sign in. Theoretical today (the duplicate-phone report filters those rows), cheap to refuse.
        if (survivor.IsRetiredByMerge || survivor.IsKeysReleased)
            throw new InvalidOperationException("identity_repair.survivor_unavailable");

        var now = DateTimeOffset.UtcNow;
        var merge = AccountMerge.Start(
            command.Operator.Actor, command.SurvivorAccountId, command.RetiredAccountId, reason, now);
        _store.Add(merge);

        // Platform-local moves (DEC-137 §4): external logins unconditionally, email only if the survivor
        // has none, then the retired row is disabled and its keys (UserName, PhoneNumber) freed — #7005.
        await _store.MoveExternalLoginsAsync(command.SurvivorAccountId, command.RetiredAccountId, cancellationToken)
            .ConfigureAwait(false);
        survivor.ReceiveMergedEmail(retired.Email, retired.NormalizedEmail);
        retired.RetireForMerge(merge.Id);

        merge.CompletePlatformStep(now);

        _audit.StageChange(
            command.Operator, OperatorAuditActions.UsersMerge, OperatorAuditSubjectKind.User,
            command.SurvivorAccountId, null, $"{reason} (retired: {command.RetiredAccountId}, merge: {merge.Id})");

        await _store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new MergeAccountsResult(merge.Id);
    }

    private async Task<FlowOSUser> FindAsync(Guid accountId, CancellationToken cancellationToken)
        => await _store.FindAsync(accountId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("identity_repair.not_a_pair");
}
