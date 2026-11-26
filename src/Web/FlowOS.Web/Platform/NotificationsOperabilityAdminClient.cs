// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>Whether a section's data is present — a failed read is <see cref="Known"/> == false, never a
/// fabricated empty/zero (spec: docs/ui/pages/platform/notifications/spec.md → *Unknown is not zero*).</summary>
public sealed record OperabilitySection<T>(bool Known, T? Value)
{
    public static OperabilitySection<T> Ok(T value) => new(true, value);

    public static OperabilitySection<T> Unknown() => new(false, default);
}

/// <summary>One (studio, channel, failure code) group as the page shows it — the studio NAME resolved as a
/// decoration, never a dependency (same discipline as <c>OperatorAuditAdminClient.TryResolveStudiosAsync</c>):
/// a failed name lookup falls back to the raw id rather than failing a page whose evidence is already in
/// hand.</summary>
public sealed record NotificationFailureView(
    Guid TenantId, string? StudioName, NotificationChannel Channel, string FailureCode, int Count, DateTimeOffset LastFailedAtUtc);

/// <summary>
/// #5988's two independent sections — cross-tenant notification delivery failures, and SMS issuance —
/// composed from the Notifications and Platform modules the same way <c>MetricsAdminClient</c> composes
/// #5990's four: each fetched and failing on its own, so one section's outage never blanks the page.
/// Neither reads a subject or a recipient, so neither writes an operator audit entry (ADR-0022 §2 —
/// "not audited: queue lists that carry no personal data").
/// </summary>
public interface IPlatformNotificationsAdminClient
{
    Task<OperabilitySection<IReadOnlyList<NotificationFailureView>>> GetFailuresAsync(CancellationToken cancellationToken);

    Task<OperabilitySection<int>> GetSmsIssuedCountAsync(CancellationToken cancellationToken);
}

public sealed class NotificationsOperabilityAdminClient : IPlatformNotificationsAdminClient
{
    // Fixed window, no picker — the same reasoning `/platform/metrics` states in full: a window that can
    // move invites "why did this number change" without an obvious cause.
    public static readonly TimeSpan Window = TimeSpan.FromDays(30);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;
    private readonly ILogger<NotificationsOperabilityAdminClient> _logger;

    public NotificationsOperabilityAdminClient(
        IServiceScopeFactory scopeFactory, TimeProvider clock, ILogger<NotificationsOperabilityAdminClient> logger)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
        _logger = logger;
    }

    public async Task<OperabilitySection<IReadOnlyList<NotificationFailureView>>> GetFailuresAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var now = _clock.GetUtcNow();
            var handler = scope.ServiceProvider.GetRequiredService<ListFailedNotificationsForOperatorHandler>();
            var groups = await handler
                .HandleAsync(new ListFailedNotificationsForOperatorQuery(now - Window, now), cancellationToken)
                .ConfigureAwait(false);

            var names = await TryResolveStudiosAsync(groups, cancellationToken).ConfigureAwait(false);
            IReadOnlyList<NotificationFailureView> views = groups
                .Select(g => new NotificationFailureView(
                    g.TenantId,
                    names.TryGetValue(g.TenantId, out var name) ? name : null,
                    g.Channel, g.FailureCode, g.Count, g.LastFailedAtUtc))
                .OrderBy(v => v.StudioName ?? v.TenantId.ToString(), StringComparer.Ordinal)
                .ThenByDescending(v => v.Count)
                // #11449 — as the integrations list: two studios of one name keep their own rows, then the failure itself
                .ThenBy(v => v.TenantId).ThenBy(v => v.Channel).ThenBy(v => v.FailureCode, StringComparer.Ordinal)
                .ToList();

            return OperabilitySection<IReadOnlyList<NotificationFailureView>>.Ok(views);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Reading cross-tenant notification failures for the platform operability view failed");
            return OperabilitySection<IReadOnlyList<NotificationFailureView>>.Unknown();
        }
    }

    public async Task<OperabilitySection<int>> GetSmsIssuedCountAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var now = _clock.GetUtcNow();
            var handler = scope.ServiceProvider.GetRequiredService<GetSmsSpendForOperatorHandler>();
            var summary = await handler
                .HandleAsync(new GetSmsSpendForOperatorQuery(now - Window, now), cancellationToken)
                .ConfigureAwait(false);
            return OperabilitySection<int>.Ok(summary.IssuedCount);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Counting issued SMS codes for the platform operability view failed");
            return OperabilitySection<int>.Unknown();
        }
    }

    private async Task<IReadOnlyDictionary<Guid, string>> TryResolveStudiosAsync(
        IReadOnlyList<NotificationFailureGroup> groups, CancellationToken cancellationToken)
    {
        var ids = groups.Select(g => g.TenantId).Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, string>();

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
            var names = new Dictionary<Guid, string>();
            foreach (var id in ids)
            {
                if (await tenants.FindAsync(new TenantId(id), cancellationToken).ConfigureAwait(false) is { } tenant)
                    names[id] = tenant.Name;
            }

            return names;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Studio names could not be resolved for the notification failures view; rows fall back to ids");
            return new Dictionary<Guid, string>();
        }
    }
}
