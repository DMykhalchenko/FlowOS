// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Accounts;

// DEC-114: a developer exists before any studio installs anything, so the account has no tenant.
// Suspension is never automated: each path is a person's act (blueprint §1.1).
public sealed class DeveloperAccount : IPlatformOwned, IHasDomainEvents
{
    public const int DisplayNameMaxLength = 120;
    public const int ReasonMaxLength = 500;

    private readonly List<object> _domainEvents = [];

    public DeveloperAccountId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string DisplayName { get; private set; } = string.Empty;
    public DateTimeOffset RegisteredAt { get; private set; }
    public DateTimeOffset? VerifiedAt { get; private set; }
    public DateTimeOffset? SuspendedAt { get; private set; }
    public DeveloperSuspensionKind? SuspensionKind { get; private set; }
    public string? SuspensionReason { get; private set; }
    public PlatformActorId? SuspendedByOperatorId { get; private set; }

    public bool IsSuspended => SuspendedAt is not null;
    public bool IsVerified => VerifiedAt is not null;

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    private DeveloperAccount() { }

    public static DeveloperAccount Register(PlatformActorId actorId, string displayName, DateTimeOffset now)
    {
        var name = displayName.Trim();
        if (name.Length is 0 or > DisplayNameMaxLength)
            throw new InvalidOperationException("developer_platform.display_name_invalid");

        var account = new DeveloperAccount
        {
            Id = DeveloperAccountId.New(),
            ActorId = actorId,
            DisplayName = name,
            RegisteredAt = now,
        };
        account._domainEvents.Add(new DeveloperAccountRegistered(account.Id, actorId, now));
        return account;
    }

    public void Verify(PlatformActorId operatorId, string reason, DateTimeOffset now)
    {
        var text = RequireOperatorReason(reason);
        if (IsSuspended)
            throw new InvalidOperationException("developer_platform.account_suspended");
        if (IsVerified)
            return;

        VerifiedAt = now;
        _domainEvents.Add(new DeveloperAccountVerified(Id, ActorId, operatorId, text, now));
    }

    public void SuspendSelf(DateTimeOffset now)
    {
        if (IsSuspended)
            return;

        Suspend(DeveloperSuspensionKind.Self, reason: null, operatorId: null, now);
    }

    // Also replaces a self-suspension: otherwise the developer could suspend first and reinstate after the finding.
    // A security finding also replaces a complaint one; a complaint never replaces a security finding.
    public void SuspendForAbuse(DeveloperSuspensionKind kind, string reason, PlatformActorId operatorId, DateTimeOffset now)
    {
        if (kind == DeveloperSuspensionKind.Self)
            throw new InvalidOperationException("developer_platform.suspension_kind_invalid");
        var text = reason?.Trim() ?? string.Empty;
        if (text.Length is 0 or > ReasonMaxLength)
            throw new InvalidOperationException("developer_platform.suspension_reason_invalid");
        if (SuspensionKind == DeveloperSuspensionKind.Security || SuspensionKind == kind)
            return;

        Suspend(kind, text, operatorId, now);
    }

    public void ReinstateSelf(DateTimeOffset now)
    {
        if (!IsSuspended)
            return;
        if (SuspensionKind != DeveloperSuspensionKind.Self)
            throw new InvalidOperationException("developer_platform.reinstatement_needs_operator");

        Reinstate(operatorId: null, reason: null, now);
    }

    public void ReinstateByOperator(PlatformActorId operatorId, string reason, DateTimeOffset now)
    {
        var text = RequireOperatorReason(reason);
        if (!IsSuspended)
            return;
        if (SuspensionKind == DeveloperSuspensionKind.Self)
            throw new InvalidOperationException("developer_platform.reinstatement_needs_developer");

        Reinstate(operatorId, text, now);
    }

    // DEC-306: every change an operator makes carries a reason; it travels on the event into the audit trail.
    private static string RequireOperatorReason(string reason)
    {
        var text = reason?.Trim() ?? string.Empty;
        if (text.Length is 0 or > ReasonMaxLength)
            throw new InvalidOperationException("developer_platform.operator_reason_invalid");
        return text;
    }

    private void Suspend(DeveloperSuspensionKind kind, string? reason, PlatformActorId? operatorId, DateTimeOffset now)
    {
        SuspendedAt = now;
        SuspensionKind = kind;
        SuspensionReason = reason;
        SuspendedByOperatorId = operatorId;
        _domainEvents.Add(new DeveloperAccountSuspended(Id, ActorId, kind, operatorId, reason, now));
    }

    private void Reinstate(PlatformActorId? operatorId, string? reason, DateTimeOffset now)
    {
        SuspendedAt = null;
        SuspensionKind = null;
        SuspensionReason = null;
        SuspendedByOperatorId = null;
        _domainEvents.Add(new DeveloperAccountReinstated(Id, ActorId, operatorId, reason, now));
    }
}
