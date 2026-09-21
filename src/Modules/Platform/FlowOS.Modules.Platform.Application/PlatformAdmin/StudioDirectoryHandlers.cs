// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

public sealed record ListStudiosForOperatorQuery(
    OperatorContext Operator, string? Term, int Skip = 0, int Take = ListStudiosForOperatorQuery.DefaultPageSize)
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 50;
}

/// <summary>
/// The studio directory. A search WITH a term is audited (masked) BEFORE any row is read, so a failed insert
/// returns no data (ADR-0022 §1, §2); a list with no term carries no personal data and is not audited.
/// </summary>
public sealed class ListStudiosForOperatorHandler
{
    private readonly IPlatformAdminStudioRepository _studios;
    private readonly OperatorAuditTrail _trail;

    public ListStudiosForOperatorHandler(IPlatformAdminStudioRepository studios, OperatorAuditTrail trail)
    {
        _studios = studios;
        _trail = trail;
    }

    public async Task<StudioPage> HandleAsync(ListStudiosForOperatorQuery query, CancellationToken cancellationToken)
    {
        var term = string.IsNullOrWhiteSpace(query.Term) ? null : query.Term.Trim();
        var take = Math.Clamp(query.Take, 1, ListStudiosForOperatorQuery.MaxPageSize);
        var skip = Math.Max(query.Skip, 0);

        if (term is not null)
            await _trail.RecordSearchAsync(query.Operator, OperatorAuditActions.StudiosSearch, term, cancellationToken)
                .ConfigureAwait(false);

        return await _studios.ListAsync(term, skip, take, cancellationToken).ConfigureAwait(false);
    }
}

public sealed record GetStudioForOperatorQuery(OperatorContext Operator, Guid StudioId);

/// <summary>The subscription's state as the studio detail shows it — a summary, not the invoice detail (#5983).</summary>
public sealed record StudioSubscriptionSummary(
    SubscriptionPlan Plan, SubscriptionStatus Status, DateTimeOffset StartedAtUtc, bool CancelRequested);

public sealed record StudioDetail(
    StudioCore Studio,
    IReadOnlyList<StudioStatusChange> StatusHistory,
    StudioOwners Owners,
    StudioSubscriptionSummary? Subscription);

/// <summary>
/// One studio, composed from the Platform module's own reads. A studio that does not exist writes NO entry —
/// nothing was opened. An existing one writes exactly one <c>platform.studios.open</c> entry, before the data
/// is returned. The Payments and Integrations sections are composed by the Web layer from those modules' own
/// platform-admin queries (ADR-0022 §3: no module reads another's schema).
/// </summary>
public sealed class GetStudioForOperatorHandler
{
    public const int OwnerCap = 20;
    public const int HistoryCap = 50;

    private readonly IPlatformAdminStudioRepository _studios;
    private readonly ISubscriptionRepository _subscriptions;
    private readonly OperatorAuditTrail _trail;

    public GetStudioForOperatorHandler(
        IPlatformAdminStudioRepository studios, ISubscriptionRepository subscriptions, OperatorAuditTrail trail)
    {
        _studios = studios;
        _subscriptions = subscriptions;
        _trail = trail;
    }

    public async Task<StudioDetail?> HandleAsync(GetStudioForOperatorQuery query, CancellationToken cancellationToken)
    {
        var studio = await _studios.FindAsync(query.StudioId, cancellationToken).ConfigureAwait(false);
        if (studio is null)
            return null;

        await _trail.RecordOpenAsync(
            query.Operator, OperatorAuditActions.StudiosOpen, OperatorAuditSubjectKind.Studio,
            studio.Id, studio.Id, cancellationToken).ConfigureAwait(false);

        var history = await _studios.ListStatusChangesAsync(studio.Id, HistoryCap, cancellationToken).ConfigureAwait(false);
        var owners = await _studios.ListOwnersAsync(studio.Id, OwnerCap, cancellationToken).ConfigureAwait(false);
        var subscription = await _subscriptions
            .FindBySubjectAsync(SubscriptionSubject.Studio(new TenantId(studio.Id)), cancellationToken).ConfigureAwait(false);

        return new StudioDetail(
            studio,
            history,
            owners,
            subscription is null
                ? null
                : new StudioSubscriptionSummary(subscription.Plan, subscription.Status, subscription.StartedAt, subscription.CancelRequested));
    }
}
