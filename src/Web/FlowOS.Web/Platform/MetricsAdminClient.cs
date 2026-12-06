// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Analytics;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Web.Security;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>Why a section's data is or isn't present — distinct from a plain bool because "the caller may
/// not see this" (<see cref="Forbidden"/>) is a different fact from "we tried and failed"
/// (<see cref="Unknown"/>): the first is enforced by policy, the second is unknown, not zero.</summary>
public enum MetricAccess { Ok, Unknown, Forbidden }

/// <summary>One section of the metrics page. <see cref="Value"/> is <c>default</c> unless
/// <see cref="Access"/> is <see cref="MetricAccess.Ok"/> — never read it without checking <see cref="Access"/>
/// first (spec: docs/ui/pages/platform/metrics/spec.md → *Unknown is not zero*).</summary>
public sealed record MetricSection<T>(MetricAccess Access, T? Value, DateTimeOffset? ProjectionUpdatedAtUtc)
{
    public static MetricSection<T> Ok(T value, DateTimeOffset? projectionUpdatedAtUtc = null) =>
        new(MetricAccess.Ok, value, projectionUpdatedAtUtc);

    public static MetricSection<T> Unknown() => new(MetricAccess.Unknown, default, null);

    public static MetricSection<T> Forbidden() => new(MetricAccess.Forbidden, default, null);
}

/// <summary>
/// #5990's four independent sections. Every method fetches and fails on its own — the same shape
/// <see cref="IPlatformWorkQueueClient"/> uses — so one section's failure never blanks the page.
/// </summary>
public interface IMetricsAdminClient
{
    Task<MetricSection<IReadOnlyDictionary<TenantStatus, int>>> GetStudioCountsAsync(CancellationToken cancellationToken);

    Task<MetricSection<IReadOnlyDictionary<SubscriptionStatus, int>>> GetSubscriptionCountsAsync(CancellationToken cancellationToken);

    Task<MetricSection<long>> GetSignupsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The payment funnel — Admin-gated, and enforced HERE: <paramref name="caller"/> is checked against
    /// <see cref="AuthorizationPolicies.PlatformAdmin"/> before the query handler is ever called, so a
    /// Support/Operator caller gets <see cref="MetricAccess.Forbidden"/> with no data, not a value it must
    /// be trusted to hide (owner comment on #5990).
    /// </summary>
    Task<MetricSection<PaymentFunnelCounts>> GetPaymentFunnelAsync(ClaimsPrincipal caller, CancellationToken cancellationToken);

    /// <summary>
    /// New bookings by the channel of their first touch over the last four weeks (D52-V3, #9981 b) — sums only, platform-wide, read at the same Support level as the page. Its own scope, and its own failure:
    /// a failed read is «unknown», never a row of zeros.
    /// </summary>
    Task<MetricSection<FirstTouchSources>> GetFirstTouchBookingsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Active spaces, bookings of the last seven days and Pro spaces by city (DEC-316, #7581) — sums only, never a studio, read at the same Support level as the page. A city with fewer than
    /// <see cref="MetricsByCity.MinSpacesPerCity"/> spaces is not named. «Unknown» when the projector has never run: every count would be a true zero over an unprojected window.
    /// </summary>
    Task<MetricSection<IReadOnlyList<CityMetricsRow>>> GetByCityAsync(CancellationToken cancellationToken);
}

public sealed record PaymentFunnelCounts(long Created, long Completed, long Failed, long Expired);

public sealed class MetricsAdminClient : IMetricsAdminClient
{
    // #5990's fixed window — see spec → "Four independent sections" for why it does not move.
    public static readonly TimeSpan Window = TimeSpan.FromDays(30);

    // EventRollup.EventType stores OutboxMessage.EventType verbatim (AnalyticsProjector.ApplyEventRollupAsync)
    // — the fully-qualified CLR type name, not the short one PaymentsFunnelDimensionExtractor's Catalog uses.
    private static readonly string SignupEventType = typeof(PractitionerProfileCreated).FullName!;
    private static readonly string BookingEventType = typeof(BookingCreated).FullName!;

    // The week the by-city table counts bookings over — the same seven days the SMS tile reads.
    public static readonly TimeSpan ByCityWindow = TimeSpan.FromDays(7);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IPlatformRoleGate _roles;
    private readonly TimeProvider _clock;
    private readonly ILogger<MetricsAdminClient> _logger;

    public MetricsAdminClient(
        IServiceScopeFactory scopeFactory, IPlatformRoleGate roles, TimeProvider clock,
        ILogger<MetricsAdminClient> logger)
    {
        _scopeFactory = scopeFactory;
        _roles = roles;
        _clock = clock;
        _logger = logger;
    }

    public async Task<MetricSection<IReadOnlyDictionary<TenantStatus, int>>> GetStudioCountsAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<GetStudioStatusCountsQueryHandler>();
            var counts = await handler.HandleAsync(new GetStudioStatusCountsQuery(), cancellationToken).ConfigureAwait(false);
            return MetricSection<IReadOnlyDictionary<TenantStatus, int>>.Ok(counts);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Counting studios by status for the platform metrics page failed");
            return MetricSection<IReadOnlyDictionary<TenantStatus, int>>.Unknown();
        }
    }

    public async Task<MetricSection<IReadOnlyDictionary<SubscriptionStatus, int>>> GetSubscriptionCountsAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<GetSubscriptionStatusCountsQueryHandler>();
            var counts = await handler.HandleAsync(new GetSubscriptionStatusCountsQuery(), cancellationToken).ConfigureAwait(false);
            return MetricSection<IReadOnlyDictionary<SubscriptionStatus, int>>.Ok(counts);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Counting subscriptions by status for the platform metrics page failed");
            return MetricSection<IReadOnlyDictionary<SubscriptionStatus, int>>.Unknown();
        }
    }

    public async Task<MetricSection<long>> GetSignupsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var reader = scope.ServiceProvider.GetRequiredService<IPlatformMetricsAnalyticsReader>();
            var now = _clock.GetUtcNow();
            var reading = await reader.ReadAsync(now - Window, now, SignupEventType, cancellationToken).ConfigureAwait(false);
            // The projector has never run on this environment: every rollup count is a true zero over an
            // unprojected window, indistinguishable from "nothing happened" — unknown, not zero.
            if (reading.ProjectionUpdatedAtUtc is null)
                return MetricSection<long>.Unknown();

            return MetricSection<long>.Ok(reading.Signups, reading.ProjectionUpdatedAtUtc);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Reading the new-practitioners rollup for the platform metrics page failed");
            return MetricSection<long>.Unknown();
        }
    }

    public async Task<MetricSection<IReadOnlyList<CityMetricsRow>>> GetByCityAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var reader = scope.ServiceProvider.GetRequiredService<IPlatformMetricsAnalyticsReader>();
            var now = _clock.GetUtcNow();
            var counts = await reader.ReadByTenantAsync(now - ByCityWindow, now, BookingEventType, cancellationToken).ConfigureAwait(false);
            if (counts.ProjectionUpdatedAtUtc is null)
                return MetricSection<IReadOnlyList<CityMetricsRow>>.Unknown();

            var handler = scope.ServiceProvider.GetRequiredService<GetMetricsByCityQueryHandler>();
            var rows = await handler.HandleAsync(new GetMetricsByCityQuery(counts.ByTenant), cancellationToken).ConfigureAwait(false);
            return MetricSection<IReadOnlyList<CityMetricsRow>>.Ok(rows, counts.ProjectionUpdatedAtUtc);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Reading the metrics by city for the platform metrics page failed");
            return MetricSection<IReadOnlyList<CityMetricsRow>>.Unknown();
        }
    }

    public async Task<MetricSection<FirstTouchSources>> GetFirstTouchBookingsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<GetFirstTouchBookingCountsQueryHandler>();
            var now = _clock.GetUtcNow();

            // Four Monday-aligned weeks, the last one the current (partial) week: the handler's own buckets, so a booking is never counted in two of them.
            var (firstWeek, from) = FirstTouchSources.WindowAt(now);

            var weeks = await handler.HandleAsync(new GetFirstTouchBookingCountsQuery(from, now), cancellationToken).ConfigureAwait(false);
            return MetricSection<FirstTouchSources>.Ok(FirstTouchSources.From(weeks, firstWeek));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Reading bookings by first touch for the platform metrics page failed");
            return MetricSection<FirstTouchSources>.Unknown();
        }
    }

    public async Task<MetricSection<PaymentFunnelCounts>> GetPaymentFunnelAsync(
        ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        // Checked BEFORE the handler is ever called — a Support/Operator caller never causes the rollup
        // to be read, let alone returned. The page's own gate is a second, independent copy of this same
        // check via the same IAuthorizationService; this one is what makes the omission the client's
        // responsibility rather than the page's alone (spec → "Payment funnel").
        if (!await _roles.IsAtLeastAdminAsync(caller).ConfigureAwait(false))
            return MetricSection<PaymentFunnelCounts>.Forbidden();

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var reader = scope.ServiceProvider.GetRequiredService<IPlatformMetricsAnalyticsReader>();
            var now = _clock.GetUtcNow();
            var reading = await reader.ReadAsync(now - Window, now, SignupEventType, cancellationToken).ConfigureAwait(false);
            if (reading.ProjectionUpdatedAtUtc is null)
                return MetricSection<PaymentFunnelCounts>.Unknown();

            return MetricSection<PaymentFunnelCounts>.Ok(
                new PaymentFunnelCounts(reading.FunnelCreated, reading.FunnelCompleted, reading.FunnelFailed, reading.FunnelExpired),
                reading.ProjectionUpdatedAtUtc);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Reading the payment funnel rollup for the platform metrics page failed");
            return MetricSection<PaymentFunnelCounts>.Unknown();
        }
    }
}
