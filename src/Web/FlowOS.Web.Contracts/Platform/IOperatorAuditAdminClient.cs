// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Audit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Platform;

/// <summary>Who an audit row says acted. Sentinels are kinds, not ids, so the page can render words for them.</summary>
public enum AuditActorKind
{
    /// <summary>A real operator account; <see cref="AuditActorView.Display"/> is its email or masked phone, when it still resolves.</summary>
    Operator,

    /// <summary>The retention sweep (<see cref="OperatorAuditEntry.SystemActor"/>).</summary>
    System,

    /// <summary>An actor recorded only as a string — a migrated row, or a studio Host / provisioning write.</summary>
    Recorded,
}

public sealed record AuditActorView(AuditActorKind Kind, Guid Id, string? Display);

public sealed record AuditEntryView(
    Guid Id,
    string Action,
    DateTimeOffset OccurredAtUtc,
    AuditActorView Actor,
    OperatorAuditSubjectKind? SubjectKind,
    Guid? SubjectId,
    Guid? StudioId,
    string? StudioName,
    string? Reason,
    string? SearchTerm,
    IReadOnlyList<OperatorAuditFieldChange>? Changes = null);

/// <param name="AsOfUtc">The snapshot this page was read against; hand it back for the NEXT page of the same list,
/// or the offset drifts (each load writes a view entry at the top of a newest-first log).</param>
public sealed record AuditPageView(IReadOnlyList<AuditEntryView> Items, bool HasMore, int Skip, DateTimeOffset AsOfUtc);

public sealed record AuditLogResult<T>(T? Value, string? Error)
{
    public bool Ok => Error is null;

    public static AuditLogResult<T> Success(T value) => new(value, null);

    public static AuditLogResult<T> Fail(string error) => new(default, error);
}

/// <summary>
/// The operator audit trail, read (#5973). A platform-admin-only client, separate from any person-facing one
/// (the <c>IPrivacyRequestAdminClient</c> precedent): every row names an operator's interest in other people.
/// </summary>
public interface IOperatorAuditAdminClient
{
    Task<AuditLogResult<AuditPageView>> ListAsync(
        OperatorContext operatorContext, OperatorAuditFilter filter, int skip, DateTimeOffset? asOfUtc, CancellationToken cancellationToken);
}
