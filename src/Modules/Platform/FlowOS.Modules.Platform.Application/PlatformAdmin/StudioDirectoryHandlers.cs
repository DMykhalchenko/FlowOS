// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

public sealed record ListStudiosForOperatorQuery(
    OperatorContext Operator, string? Term, int Skip = 0, int Take = ListStudiosForOperatorQuery.DefaultPageSize,
    StudioListFilter Filter = StudioListFilter.All)
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 50;
}

/// <summary>
/// The studio directory. A search WITH a term is audited (masked) BEFORE its rows are returned, so a failed
/// insert returns no data (ADR-0022 §1, §2); a list with no term carries no personal data and is not audited.
/// The read runs first: a search whose read failed showed nothing, so it leaves no entry claiming it did.
/// </summary>
public sealed class ListStudiosForOperatorHandler
{
    private readonly IPlatformAdminStudioRepository _studios;
    private readonly ISubscriptionRepository _subscriptions;
    private readonly OperatorAuditTrail _trail;
    private readonly TimeProvider _clock;

    public ListStudiosForOperatorHandler(
        IPlatformAdminStudioRepository studios, ISubscriptionRepository subscriptions, OperatorAuditTrail trail, TimeProvider clock)
    {
        _studios = studios;
        _subscriptions = subscriptions;
        _trail = trail;
        _clock = clock;
    }

    public async Task<StudioPage> HandleAsync(ListStudiosForOperatorQuery query, CancellationToken cancellationToken)
    {
        var term = string.IsNullOrWhiteSpace(query.Term) ? null : query.Term.Trim();
        var take = Math.Clamp(query.Take, 1, ListStudiosForOperatorQuery.MaxPageSize);
        var skip = Math.Max(query.Skip, 0);

        // Which studios grant Pro right now is the aggregate's own rule (Subscription.GrantsPro), read here once so the chip, its count and the
        // rows' tariff all say the same thing; the directory query only narrows by ids.
        var now = _clock.GetUtcNow();
        var proIds = (await _subscriptions.ListForStudiosAsync(cancellationToken).ConfigureAwait(false))
            .Where(s => s.GrantsPro(now))
            .Select(s => s.Subject.Id)
            .ToHashSet();

        var onlyStatus = query.Filter == StudioListFilter.Suspended ? TenantStatus.Suspended : (TenantStatus?)null;
        IReadOnlyCollection<Guid>? onlyIds = query.Filter == StudioListFilter.Pro ? proIds : null;

        var page = await _studios.ListAsync(term, skip, take, onlyStatus, onlyIds, cancellationToken).ConfigureAwait(false);
        page = page with
        {
            Items = [.. page.Items.Select(i => i with { HasPro = proIds.Contains(i.Id) })],
            ProCount = proIds.Count,
        };

        if (term is not null)
            await ReadAudit.RunAsync(
                () => _trail.RecordSearchAsync(query.Operator, OperatorAuditActions.StudiosSearch, term, cancellationToken))
                .ConfigureAwait(false);

        return page;
    }
}

// Shared by every operator-read handler under PlatformAdmin/ (studios, subscriptions, …) — the wrapping
// is identical regardless of which read it guards.
internal static class ReadAudit
{
    // Only the audit write is wrapped: whatever it throws means «no entry», and the caller must not return data.
    internal static async Task RunAsync(Func<Task> write)
    {
        try
        {
            await write().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new OperatorAuditFailedException(ex);
        }
    }
}

public sealed record GetStudioForOperatorQuery(OperatorContext Operator, Guid StudioId);

/// <summary>The subscription's state as the studio detail shows it — a summary, not the invoice detail (#5983).</summary>
public sealed record StudioSubscriptionSummary(
    SubscriptionPlan Plan, SubscriptionStatus Status, DateTimeOffset StartedAtUtc, bool CancelRequested, bool GraceOffered = false);

public sealed record StudioDetail(
    StudioCore Studio,
    IReadOnlyList<StudioStatusChange> StatusHistory,
    StudioOwners Owners,
    StudioSubscriptionSummary? Subscription);

/// <summary>
/// One studio, composed from the Platform module's own reads. A studio that does not exist writes NO entry —
/// nothing was opened. An existing one writes exactly one <c>platform.studios.open</c> entry, after its reads
/// and before the data is returned. The Payments and Integrations sections are composed by the Web layer from those modules' own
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

        var history = await _studios.ListStatusChangesAsync(studio.Id, HistoryCap, cancellationToken).ConfigureAwait(false);
        var owners = await _studios.ListOwnersAsync(studio.Id, OwnerCap, cancellationToken).ConfigureAwait(false);
        var subscription = await _subscriptions
            .FindBySubjectAsync(SubscriptionSubject.Studio(new TenantId(studio.Id)), cancellationToken).ConfigureAwait(false);

        // Every read has succeeded and nothing has been returned: the opening is recorded now, so a failed read
        // leaves no entry for a view the operator never saw, and a failed entry returns nothing.
        await ReadAudit.RunAsync(() => _trail.RecordOpenAsync(
            query.Operator, OperatorAuditActions.StudiosOpen, OperatorAuditSubjectKind.Studio,
            studio.Id, studio.Id, cancellationToken)).ConfigureAwait(false);

        return new StudioDetail(
            studio,
            history,
            owners,
            subscription is null
                ? null
                : new StudioSubscriptionSummary(
                    subscription.Plan, subscription.Status, subscription.StartedAt, subscription.CancelRequested,
                    GraceOffered: subscription.Status is SubscriptionStatus.PastDue or SubscriptionStatus.Suspended
                        && !subscription.SuspendedByOperator && !subscription.GraceGrantedInCase));
    }
}
