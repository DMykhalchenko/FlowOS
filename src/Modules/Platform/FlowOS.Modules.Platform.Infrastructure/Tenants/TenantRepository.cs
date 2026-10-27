// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Tenants;

public sealed class TenantRepository : ITenantRepository, ITenantStatusQuery, ITenantSuspensionReasonQuery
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

    public Task<SuspensionDisplayReason> GetDisplayReasonAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.Tenants
              .Where(t => t.Id == tenantId)
              .Select(t => t.SuspensionDisplayReason)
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
        // The operator actions (suspend / activate / deactivate) are audited by their handlers, which hold the
        // acting operator's PlatformActorId. What is left here is a studio's own settings change, whose actor
        // is only a string ("seed", "provisioning", a Host) — recorded in the same transaction under the
        // legacy sentinel, with the string kept, rather than inventing an operator identity for it.
        var tenant = _db.ChangeTracker
            .Entries<Tenant>()
            .Select(e => e.Entity)
            .FirstOrDefault(t => t.DomainEvents.Any());

        if (tenant is not null)
        {
            foreach (var evt in tenant.DomainEvents.OfType<StudioSettingsUpdated>())
            {
                _db.Set<OperatorAuditEntry>().Add(OperatorAuditEntry.RecordStudioSettingsUpdate(
                    evt.Actor, evt.TenantId.Value, evt.OccurredAtUtc));
            }
        }

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
