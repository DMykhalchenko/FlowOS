// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Events;

namespace FlowOS.Modules.Platform.Domain.Merges;

// #5975, action A / DEC-137 — the record of one operator-initiated account merge. Distinct from FlowOSUser
// itself: "is a merge on this pair already running" is a question no single module's DbContext can answer
// once the retired account's records start moving across module boundaries (DEC-137 §6), so it lives as its
// own aggregate rather than as a flag on FlowOSUser.
//
// ActorId is the OPERATOR who initiated the merge (IPlatformOwned attribution — same convention as
// OperatorAuditEntry.ActorId), never the survivor or the retired account: this row belongs to the action,
// not to either person merged.
public sealed class AccountMerge : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    public Guid Id { get; private set; }

    public PlatformActorId ActorId { get; private set; } // the operator

    public Guid SurvivorAccountId { get; private set; }

    public Guid RetiredAccountId { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public AccountMergeStatus Status { get; private set; }

    public DateTimeOffset StartedAtUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    private AccountMerge() { }

    // DEC-137 §6: "orchestrated, idempotent, re-runnable" — but the ONLY step this slice performs
    // synchronously, in its own transaction, is the Platform-local one (external logins, email, disabling
    // the retired row): every other module's re-pointing is its own step behind the outbox (#6090-6095),
    // raised for via PlatformAccountsMerged and consumed idempotently, with no callback into this
    // aggregate — DEC-137 §2 already forbids undo, so once the retired account is disabled a half-drained
    // outbox is never a live duplicate, only a page that reads "merge in progress" until it catches up
    // (spec → *Repair actions* → *After the action*). This aggregate therefore tracks completion of its
    // OWN (Platform-local) step only, not the sibling modules'.
    public static AccountMerge Start(
        PlatformActorId operatorId, Guid survivorAccountId, Guid retiredAccountId, string reason, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("identity_repair.reason_required");
        if (survivorAccountId == retiredAccountId)
            throw new InvalidOperationException("identity_repair.not_a_pair");

        var merge = new AccountMerge
        {
            Id = Guid.NewGuid(),
            ActorId = operatorId,
            SurvivorAccountId = survivorAccountId,
            RetiredAccountId = retiredAccountId,
            Reason = reason.Trim(),
            Status = AccountMergeStatus.InProgress,
            StartedAtUtc = now,
        };
        return merge;
    }

    // The Platform-local step (external logins, email move, retired-account disable) has committed in the
    // same unit of work as this call. Raising the event here — not in Start — means a merge that is
    // persisted but whose local step somehow never runs never announces itself to the sibling modules.
    public void CompletePlatformStep(DateTimeOffset now)
    {
        if (Status != AccountMergeStatus.InProgress)
            throw new InvalidOperationException("identity_repair.merge_in_progress");

        Status = AccountMergeStatus.Completed;
        CompletedAtUtc = now;
        _domainEvents.Add(new PlatformAccountsMerged(SurvivorAccountId, RetiredAccountId, Id, ActorId, now));
    }
}
