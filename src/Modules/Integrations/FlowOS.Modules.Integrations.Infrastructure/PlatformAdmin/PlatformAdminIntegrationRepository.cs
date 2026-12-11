// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.PlatformAdmin;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.PlatformAdmin;

// Reads a studio's integrations for someone who is NOT the studio (ADR-0022 §3), hence the [CrossTenantRead]
// interface. Every query is a projection, so the token references, the provider account reference and the
// error text are never even materialised.
//
// A failure is only what a module RECORDED, and three places record one, each with a date:
//   - the integration event log, for a connect / token-refresh that failed (ErrorCode set);
//   - the integration itself, while it sits in Error or Degraded (UpdatedAt is when it got there);
//   - a calendar-sync record that failed or was abandoned (UpdatedAt is its last attempt).
// The latest of those is reported; none means «none recorded», and this reader never probes a provider.
public sealed class PlatformAdminIntegrationRepository : IPlatformAdminIntegrationRepository
{
    private readonly IntegrationsDbContext _db;

    public PlatformAdminIntegrationRepository(IntegrationsDbContext db) => _db = db;

    public async Task<IReadOnlyList<StudioIntegration>> ListForStudioAsync(Guid studioId, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(studioId);

        var accounts = await _db.ExternalAccounts.AsNoTracking()
            .Where(a => a.TenantId == tenant)
            .Select(a => new { a.Provider, a.Capability, a.IsConnected, a.ConnectedAt })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var integrations = await _db.TenantIntegrations.AsNoTracking()
            .Where(i => i.TenantId == tenant)
            .Select(i => new { i.Id, i.Provider, i.Capability, i.Status, i.UpdatedAt })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var loggedFailures = await _db.IntegrationEventLogs.AsNoTracking()
            .Where(e => e.TenantId == tenant && e.ErrorCode != null)
            .GroupBy(e => new { e.Provider, e.Capability })
            .Select(g => new { g.Key.Provider, g.Key.Capability, At = g.Max(e => e.OccurredAt) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var syncFailures = await _db.TenantCalendarSyncRecords.AsNoTracking()
            .Where(r => r.TenantId == tenant
                && (r.State == CalendarSyncState.Failed || r.State == CalendarSyncState.Abandoned))
            .GroupBy(r => r.TenantIntegrationId)
            .Select(g => new { IntegrationId = g.Key, At = g.Max(r => r.UpdatedAt) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var keys = accounts.Select(a => (a.Provider, a.Capability))
            .Concat(integrations.Select(i => (i.Provider, i.Capability)))
            .Distinct()
            .Order()
            .ToList();

        return keys.Select(key =>
        {
            var connected = accounts.Where(a => (a.Provider, a.Capability) == key && a.IsConnected).ToList();

            var failures = new List<DateTimeOffset>();
            failures.AddRange(loggedFailures.Where(f => (f.Provider, f.Capability) == key).Select(f => f.At));
            foreach (var integration in integrations.Where(i => (i.Provider, i.Capability) == key))
            {
                if (integration.Status is IntegrationStatus.Error or IntegrationStatus.Degraded)
                    failures.Add(integration.UpdatedAt);
                failures.AddRange(syncFailures.Where(f => f.IntegrationId == integration.Id).Select(f => f.At));
            }

            return new StudioIntegration(
                key.Provider,
                key.Capability,
                connected.Count > 0,
                connected.Count > 0 ? connected.Max(a => a.ConnectedAt) : null,
                failures.Count > 0 ? failures.Max() : null);
        }).ToList();
    }

    public async Task<ProviderActivity> GetProviderActivityAsync(
        ExternalProvider provider, DateTimeOffset failuresSinceUtc, CancellationToken cancellationToken)
    {
        var events = _db.IntegrationEventLogs.AsNoTracking().Where(e => e.Provider == provider);

        var last = await events.MaxAsync(e => (DateTimeOffset?)e.OccurredAt, cancellationToken).ConfigureAwait(false);
        var failures = await events.CountAsync(e => e.ErrorCode != null && e.OccurredAt >= failuresSinceUtc, cancellationToken)
            .ConfigureAwait(false);

        return new ProviderActivity(last, failures);
    }

    public async Task<IReadOnlyList<IntegrationFailureGroup>> ListFailureGroupsAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        // No TenantId predicate — this is the cross-tenant read itself (ADR-0022 §3). ErrorCode != null is
        // how IntegrationEventLog marks a connect/token-refresh failure (EfIntegrationEventLogger.LogFailureAsync);
        // the log is append-only, so unlike NotificationRequest's mutable Status this counts every occurrence
        // in the window, not a current state.
        var rows = await _db.IntegrationEventLogs.AsNoTracking()
            .Where(e => e.ErrorCode != null && e.OccurredAt >= fromUtc && e.OccurredAt <= toUtc)
            .GroupBy(e => new { e.TenantId, e.Provider, e.ErrorCode })
            .Select(g => new
            {
                g.Key.TenantId,
                g.Key.Provider,
                ErrorCode = g.Key.ErrorCode!,
                Count = g.Count(),
                LastOccurredAtUtc = g.Max(e => e.OccurredAt),
            })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return rows
            .Select(r => new IntegrationFailureGroup(
                r.TenantId.Value, r.Provider, r.ErrorCode, r.Count, r.LastOccurredAtUtc))
            .ToList();
    }
}
