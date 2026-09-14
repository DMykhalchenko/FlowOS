// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Tenants;

public sealed class TenantRepository : ITenantRepository, ITenantStatusQuery
{
    private readonly PlatformDbContext _db;
    public TenantRepository(PlatformDbContext db) => _db = db;

    public Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken)
        => _db.Tenants.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken)
        => _db.Tenants.FirstOrDefaultAsync(t => t.Slug == slug, cancellationToken);

    public async Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(
        int skip, int take, CancellationToken cancellationToken, string? addressLocality = null)
    {
        var query = _db.Tenants.Where(t => t.Status == TenantStatus.Active);

        if (!string.IsNullOrWhiteSpace(addressLocality))
        {
            var trimmed = addressLocality.Trim();
            query = query.Where(t => t.AddressLocality != null && EF.Functions.ILike(t.AddressLocality, trimmed));
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query
            // #3726 — `Name` alone is not a total order, and this method is PAGED: rows with equal names
            // can come back in a different order between two queries, so the catalog can show a studio
            // twice or skip it entirely between pages. Adding the id makes the ordering total, which is
            // the property every paged caller was already assuming.
            .OrderBy(t => t.Name).ThenBy(t => t.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return (items, total);
    }

    public async Task<IReadOnlyList<Tenant>> ListActiveWithCoordinatesAsync(CancellationToken cancellationToken)
        => await _db.Tenants
            .Where(t => t.Status == TenantStatus.Active && t.Coordinates != null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<TenantStatus?> GetStatusAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.Tenants
              .Where(t => t.Id == tenantId)
              .Select(t => (TenantStatus?)t.Status)
              .FirstOrDefaultAsync(cancellationToken);

    public async Task<bool> IsBookingOpenAsync(TenantId tenantId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var tenant = await FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return tenant is not null && tenant.IsBookingOpen(nowUtc);
    }

    public async Task<int> GetCancellationWindowHoursAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var hours = await _db.Tenants
            .Where(t => t.Id == tenantId)
            .Select(t => (int?)t.CancellationWindowHours)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return hours ?? Tenant.DefaultCancellationWindowHours;
    }

    public Task AddAsync(Tenant tenant, CancellationToken cancellationToken)
    {
        _db.Tenants.Add(tenant);
        return Task.CompletedTask;
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        // Write an audit entry for every domain event before persisting.
        var tenant = _db.ChangeTracker
            .Entries<Tenant>()
            .Select(e => e.Entity)
            .FirstOrDefault(t => t.DomainEvents.Any());

        if (tenant is not null)
        {
            foreach (var evt in tenant.DomainEvents)
            {
                var entry = evt switch
                {
                    TenantSuspended s => AdminAuditLog.Record(s.TenantId, s.Actor, "Suspended", s.Reason, s.OccurredAtUtc),
                    TenantActivated a => AdminAuditLog.Record(a.TenantId, a.Actor, "Activated", null, a.OccurredAtUtc),
                    TenantDeactivated d => AdminAuditLog.Record(d.TenantId, d.Actor, "Deactivated", d.Reason, d.OccurredAtUtc),
                    StudioSettingsUpdated u => AdminAuditLog.Record(u.TenantId, u.Actor, "StudioSettingsUpdated", null, u.OccurredAtUtc),
                    _ => null
                };
                if (entry is not null)
                    _db.AdminAuditLogs.Add(entry);
            }
        }

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
