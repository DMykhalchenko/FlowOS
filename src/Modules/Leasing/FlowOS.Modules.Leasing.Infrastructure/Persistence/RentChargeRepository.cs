// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

public sealed class RentChargeRepository : IRentChargeRepository
{
    private readonly LeasingDbContext _db;

    public RentChargeRepository(LeasingDbContext db) => _db = db;

    public Task<RentCharge?> FindAsync(TenantId landlordTenantId, RentChargeId id, CancellationToken cancellationToken)
        => _db.RentCharges.FirstOrDefaultAsync(
            c => c.Id == id && c.TenantId == landlordTenantId, cancellationToken);

    public Task<RentCharge?> FindByOccurrenceAsync(TenantId landlordTenantId, string occurrenceRef, CancellationToken cancellationToken)
        => _db.RentCharges.FirstOrDefaultAsync(
            c => c.TenantId == landlordTenantId && c.OccurrenceRef == occurrenceRef, cancellationToken);

    public async Task<IReadOnlyList<RentCharge>> ListForLandlordAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
        => await _db.RentCharges
            .Where(c => c.TenantId == landlordTenantId)
            .OrderByDescending(c => c.RecordedAt)
            .ToListAsync(cancellationToken);

    public async Task<long> SumSettledForLandlordInWindowAsync(
        TenantId landlordTenantId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
        => await _db.RentCharges.AsNoTracking()
            .Where(c => c.TenantId == landlordTenantId && c.Status == RentChargeStatus.Settled && c.SettledAt >= fromUtc && c.SettledAt < toUtc)
            .SumAsync(c => (long?)c.AmountKopecks, cancellationToken).ConfigureAwait(false) ?? 0;

    public async Task<RentChargeListPage> QueryForLandlordAsync(
        TenantId landlordTenantId,
        RentChargeStatus? status,
        DateTimeOffset? monthFromUtc,
        DateTimeOffset? monthToUtc,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        var mine = _db.RentCharges.AsNoTracking().Where(c => c.TenantId == landlordTenantId);

        // «Чекає» is every Due charge, whenever it arose; «отримано» is what was settled inside the month's window.
        var dueTotal = await mine.Where(c => c.Status == RentChargeStatus.Due)
            .SumAsync(c => (long?)c.AmountKopecks, cancellationToken).ConfigureAwait(false) ?? 0;

        var settledInMonth = monthFromUtc is { } from && monthToUtc is { } to
            ? await mine.Where(c => c.Status == RentChargeStatus.Settled && c.SettledAt >= from && c.SettledAt < to)
                .SumAsync(c => (long?)c.AmountKopecks, cancellationToken).ConfigureAwait(false) ?? 0
            : 0;

        var rows = mine;
        if (status is { } wanted)
            rows = rows.Where(c => c.Status == wanted);

        // The moment a row is ABOUT: when it was settled / waived / cancelled, or recorded for a Due one.
        if (monthFromUtc is { } start && monthToUtc is { } end)
        {
            rows = rows.Where(c =>
                (c.Status == RentChargeStatus.Due && c.RecordedAt >= start && c.RecordedAt < end)
                || (c.Status == RentChargeStatus.Settled && c.SettledAt >= start && c.SettledAt < end)
                || (c.Status == RentChargeStatus.Waived && c.WaivedAt >= start && c.WaivedAt < end)
                || (c.Status == RentChargeStatus.Cancelled && c.CancelledAt >= start && c.CancelledAt < end));
        }

        var total = await rows.CountAsync(cancellationToken).ConfigureAwait(false);

        var page = await rows
            .Select(c => new
            {
                Charge = c,
                About = c.Status == RentChargeStatus.Settled ? c.SettledAt
                    : c.Status == RentChargeStatus.Waived ? c.WaivedAt
                    : c.Status == RentChargeStatus.Cancelled ? c.CancelledAt
                    : c.RecordedAt,
            })
            .OrderByDescending(x => x.About)
            .ThenByDescending(x => x.Charge.RecordedAt)
            .ThenBy(x => x.Charge.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new RentChargeListPage(
            [.. page.Select(x => new RentChargeRowDto(
                x.Charge.Id, x.Charge.Payer, x.Charge.OccurrenceRef, x.Charge.AmountKopecks, x.Charge.Status,
                x.Charge.RecordedAt, x.About ?? x.Charge.RecordedAt, x.Charge.LateCancelledAt,
                x.Charge.LateCancellationReasonCode, x.Charge.TerminalReasonCode))],
            total,
            dueTotal,
            settledInMonth);
    }

    public async Task<IReadOnlyList<RentCharge>> ListForLeaseAsync(
        TenantId landlordTenantId, HostLeaseId leaseId, CancellationToken cancellationToken)
        => await _db.RentCharges
            .Where(c => c.TenantId == landlordTenantId && c.LeaseId == leaseId)
            .ToListAsync(cancellationToken);

    // Both halves of Payer are compared, never Id alone — a TenantId and a PlatformActorId are both
    // Guids, and matching on the value while ignoring the Kind would let one subject read the other's
    // obligations.
    public async Task<IReadOnlyList<RentCharge>> ListForPayerAsync(RentPayer payer, CancellationToken cancellationToken)
        => await _db.RentCharges
            .Where(c => c.Payer.Kind == payer.Kind && c.Payer.Id == payer.Id)
            .OrderByDescending(c => c.RecordedAt)
            .ToListAsync(cancellationToken);

    public Task AddAsync(RentCharge charge, CancellationToken cancellationToken)
    {
        _db.RentCharges.Add(charge);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
