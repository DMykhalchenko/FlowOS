// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;

// The one place in Platform that reads tenants WITHOUT a TenantId predicate — every studio, whatever its
// status. That is exactly what [CrossTenantRead] on the interface marks (ADR-0022 §3), and why nothing
// outside Application/PlatformAdmin may take a dependency on it.
public sealed class PlatformAdminStudioRepository : IPlatformAdminStudioRepository
{
    private static readonly string[] StatusActions =
    [
        OperatorAuditActions.TenantsSuspend,
        OperatorAuditActions.TenantsActivate,
        OperatorAuditActions.TenantsDeactivate,
    ];

    private readonly PlatformDbContext _db;

    public PlatformAdminStudioRepository(PlatformDbContext db) => _db = db;

    public async Task<IReadOnlyDictionary<TenantStatus, int>> CountByStatusAsync(CancellationToken cancellationToken)
    {
        var counts = await _db.Tenants.AsNoTracking()
            .GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return counts.ToDictionary(c => c.Status, c => c.Count);
    }

    public async Task<IReadOnlyList<ActiveStudioLocality>> ListActiveLocalitiesAsync(CancellationToken cancellationToken)
    {
        var rows = await _db.Tenants.AsNoTracking()
            .Where(t => t.Status == TenantStatus.Active)
            .OrderBy(t => t.Slug)
            .Select(t => new { t.Id, t.AddressLocality })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. rows.Select(r => new ActiveStudioLocality(r.Id.Value, r.AddressLocality))];
    }

    public async Task<StudioPage> ListAsync(
        string? term, int skip, int take, TenantStatus? onlyStatus, IReadOnlyCollection<Guid>? onlyIds, CancellationToken cancellationToken)
    {
        var counts = await CountByStatusAsync(cancellationToken).ConfigureAwait(false);

        var query = _db.Tenants.AsNoTracking().AsQueryable();
        if (onlyStatus is { } status)
            query = query.Where(t => t.Status == status);
        if (onlyIds is not null)
        {
            var narrowed = onlyIds.Select(id => new TenantId(id)).ToList();
            query = query.Where(t => narrowed.Contains(t.Id));
        }

        if (term is not null)
        {
            var lowered = term.ToLowerInvariant();
            var ownerStudioIds = await StudiosOwnedByAsync(term, cancellationToken).ConfigureAwait(false);
            // The city is the address locality the studio itself gave (D34-S1: «Назва, місто, власник»).
            query = query.Where(t =>
                t.Name.ToLower().Contains(lowered)
                || t.Slug.ToLower().Contains(lowered)
                || (t.AddressLocality != null && t.AddressLocality.ToLower().Contains(lowered))
                || ownerStudioIds.Contains(t.Id));
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);

        // Suspended first (the state that means somebody decided something), then Active, then Deactivated —
        // the order the page groups in — and a stable order inside each group.
        var rows = await query
            .OrderBy(t => t.Status == TenantStatus.Suspended ? 0 : t.Status == TenantStatus.Active ? 1 : 2)
            .ThenBy(t => t.Name).ThenBy(t => t.Id)
            .Skip(skip).Take(take)
            .Select(t => new { t.Id, t.Name, t.Slug, t.Status, t.AddressLocality })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var ids = rows.Select(r => r.Id.Value).ToList();
        var ownerCounts = await OwnerCountsAsync(rows.Select(r => r.Id).ToList(), cancellationToken).ConfigureAwait(false);
        var since = await LatestStatusChangesAsync(
            [.. rows.Where(r => r.Status != TenantStatus.Active).Select(r => r.Id.Value)], cancellationToken).ConfigureAwait(false);

        return new StudioPage(
            [.. rows.Select(r => new StudioListItem(
                r.Id.Value, r.Name, r.Slug, r.Status,
                ownerCounts.GetValueOrDefault(r.Id.Value),
                since.TryGetValue(r.Id.Value, out var at) ? at : null,
                string.IsNullOrWhiteSpace(r.AddressLocality) ? null : r.AddressLocality))],
            total,
            counts);
    }

    public async Task<StudioCore?> FindAsync(Guid studioId, CancellationToken cancellationToken)
    {
        var id = new TenantId(studioId);
        var t = await _db.Tenants.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Id, x.Name, x.Slug, x.Status })
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return t is null ? null : new StudioCore(t.Id.Value, t.Name, t.Slug, t.Status);
    }

    public async Task<StudioOwners> ListOwnersAsync(Guid studioId, int cap, CancellationToken cancellationToken)
    {
        TenantId? studio = new TenantId(studioId);
        var query = OwnerRows().Where(o => o.TenantId == studio);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await query.OrderBy(o => o.NormalizedKey).ThenBy(o => o.Id).Take(cap).ToListAsync(cancellationToken).ConfigureAwait(false); // #11449 — by account key, like the users lookup
        return new StudioOwners([.. rows.Select(ToOwner)], total);
    }

    public async Task<IReadOnlyList<StudioStatusChange>> ListStatusChangesAsync(
        Guid studioId, int cap, CancellationToken cancellationToken)
    {
        var rows = await _db.Set<OperatorAuditEntry>().AsNoTracking()
            .Where(e => e.SubjectStudioId == studioId && StatusActions.Contains(e.Action))
            .OrderByDescending(e => e.OccurredAtUtc)
            .ThenByDescending(e => e.Id) // #11449 — the same tie-break as the audit log itself
            .Take(cap)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. rows.Select(e => new StudioStatusChange(e.Action, e.ActorId.Value, e.LegacyActor, e.Reason, e.OccurredAtUtc))];
    }

    private async Task<Dictionary<Guid, DateTimeOffset>> LatestStatusChangesAsync(
        IReadOnlyCollection<Guid> studioIds, CancellationToken cancellationToken)
    {
        if (studioIds.Count == 0)
            return [];

        var rows = await _db.Set<OperatorAuditEntry>().AsNoTracking()
            .Where(e => e.SubjectStudioId != null && studioIds.Contains(e.SubjectStudioId.Value) && StatusActions.Contains(e.Action))
            .GroupBy(e => e.SubjectStudioId!.Value)
            .Select(g => new { StudioId = g.Key, At = g.Max(e => e.OccurredAtUtc) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return rows.ToDictionary(r => r.StudioId, r => r.At);
    }

    // Owners are people, not a column: an account with the Host role whose home tenant is the studio.
    private IQueryable<OwnerRow> OwnerRows()
        => from u in _db.Users.AsNoTracking()
           join ur in _db.UserRoles on u.Id equals ur.UserId
           join r in _db.Roles on ur.RoleId equals r.Id
           where r.Name == FlowOSRoles.Host && u.TenantId != null
           select new OwnerRow
           {
               Id = u.Id,
               TenantId = u.TenantId,
               Key = u.UserName,
               NormalizedKey = u.NormalizedUserName,
               Email = u.Email,
               NormalizedEmail = u.NormalizedEmail,
               PhoneNumber = u.PhoneNumber,
           };

    private async Task<Dictionary<Guid, int>> OwnerCountsAsync(
        IReadOnlyCollection<TenantId> studioIds, CancellationToken cancellationToken)
    {
        if (studioIds.Count == 0)
            return [];

        // Scoped to the page from the Tenants side: an IN over the nullable value-converted owner column is not
        // translatable (Npgsql/EF10), but the same IN over Tenants.Id is, and the join carries it to the owners.
        var ids = studioIds.ToList();
        var rows = await (from t in _db.Tenants.AsNoTracking()
                          where ids.Contains(t.Id)
                          join o in OwnerRows() on (TenantId?)t.Id equals o.TenantId
                          select new { StudioId = t.Id, OwnerId = o.Id })
            .Distinct()
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return rows.GroupBy(r => r.StudioId.Value).ToDictionary(g => g.Key, g => g.Count());
    }

    // The same term rules as the users lookup (email / phone in every stored form / account key), so an
    // owner is found by exactly what would find their account there.
    private async Task<List<TenantId>> StudiosOwnedByAsync(string term, CancellationToken cancellationToken)
    {
        var upper = term.ToUpperInvariant();
        IQueryable<OwnerRow> query;
        if (term.Contains('@', StringComparison.Ordinal))
            query = OwnerRows().Where(o => o.NormalizedEmail == upper || o.NormalizedKey == upper);
        else if (AccountPhoneKey.TryCreate(term, out var phone))
        {
            var forms = phone.EquivalentStoredForms();
            query = OwnerRows().Where(o => forms.Contains(o.PhoneNumber!) || forms.Contains(o.Key!));
        }
        else
            query = OwnerRows().Where(o => o.NormalizedKey == upper);

        var owned = await query.Select(o => o.TenantId).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. owned.OfType<TenantId>()];
    }

    private static StudioOwner ToOwner(OwnerRow r)
    {
        var shape = r.Key is null ? AccountKeyShape.Other
            : r.Key.Contains('@', StringComparison.Ordinal) ? AccountKeyShape.Email
            : AccountPhoneKey.TryCreate(r.Key, out _) ? AccountKeyShape.Phone
            : AccountKeyShape.Other;
        var phone = string.IsNullOrEmpty(r.PhoneNumber) ? null
            : PhoneMask.Phone(AccountPhoneKey.TryCreate(r.PhoneNumber, out var key) ? key.Value : r.PhoneNumber.Trim());
        return new StudioOwner(r.Id, string.IsNullOrEmpty(r.Email) ? null : EmailMask.Mask(r.Email), phone, shape);
    }

    private sealed class OwnerRow
    {
        public Guid Id { get; init; }
        public TenantId? TenantId { get; init; }
        public string? Key { get; init; }
        public string? NormalizedKey { get; init; }
        public string? Email { get; init; }
        public string? NormalizedEmail { get; init; }
        public string? PhoneNumber { get; init; }
    }
}
