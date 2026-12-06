// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Analytics;

/// <summary>
/// The windowed rollup half of #5990's metrics page: a signup count and the payment funnel, both summed
/// from <c>EventRollup</c>/<c>PaymentFunnelRollup</c> over one window, plus the projector's own freshness.
/// </summary>
/// <param name="Signups">Every event of <paramref name="signupEventType"/> raised in the window.</param>
/// <param name="FunnelCreated">Checkouts opened (<c>Outcome == "Created"</c>), across every provider and tenant.</param>
/// <param name="FunnelCompleted">Checkouts settled (<c>Outcome == "Completed"</c>).</param>
/// <param name="FunnelFailed">Checkouts that failed (<c>Outcome == "Failed"</c>).</param>
/// <param name="FunnelExpired">Checkouts that timed out unattempted (<c>Outcome == "Expired"</c>).</param>
/// <param name="ProjectionUpdatedAtUtc">
/// <c>AnalyticsCursor.UpdatedAtUtc</c> — the projector's own last-write time. <c>null</c> on an environment
/// where the projector has never run: every count above is then a true zero over an unprojected window, and
/// the reader has no way to tell that apart from "nothing happened" — the caller renders it as unknown, not
/// zero (spec: <c>docs/ui/pages/platform/metrics/spec.md</c> → *Freshness*).
/// </param>
public sealed record PlatformMetricsAnalyticsReading(
    long Signups, long FunnelCreated, long FunnelCompleted, long FunnelFailed, long FunnelExpired,
    DateTimeOffset? ProjectionUpdatedAtUtc);

/// <summary>
/// Events of one type per tenant over one window (#7581): the sum of <c>EventRollup</c> hourly buckets that START inside
/// [since, until), keyed by tenant. An event with no tenant (a studio-less class, DEC-364) is in no key. A tenant with
/// none is absent, which is a zero only when <see cref="ProjectionUpdatedAtUtc"/> is not null — see
/// <see cref="PlatformMetricsAnalyticsReading.ProjectionUpdatedAtUtc"/>.
/// </summary>
public sealed record TenantEventCounts(IReadOnlyDictionary<Guid, long> ByTenant, DateTimeOffset? ProjectionUpdatedAtUtc);

/// <summary>
/// The reader lives in the shared kernel next to the rollups it reads (<c>AnalyticsDbContext</c> belongs to
/// no module, for the same reason the outbox context doesn't — see <c>AnalyticsDbContext</c>'s own header).
/// <paramref name="signupEventType"/> is a <b>parameter</b>, never a constant here: this project must not
/// reference a module's event type (<c>PractitionerProfileCreated</c> lives in the Practitioner module), so
/// the caller — the Web composition root, which may reference every module — passes the fully-qualified
/// event type name <c>EventRollup.EventType</c> actually stores (<c>OutboxMessage.EventType</c>, unshortened).
/// </summary>
public interface IPlatformMetricsAnalyticsReader
{
    Task<PlatformMetricsAnalyticsReading> ReadAsync(
        DateTimeOffset sinceUtc, DateTimeOffset untilUtc, string signupEventType, CancellationToken cancellationToken);

    Task<TenantEventCounts> ReadByTenantAsync(
        DateTimeOffset sinceUtc, DateTimeOffset untilUtc, string eventType, CancellationToken cancellationToken);
}
