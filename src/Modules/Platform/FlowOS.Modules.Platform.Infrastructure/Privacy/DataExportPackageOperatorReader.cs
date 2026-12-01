// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Privacy;

public sealed class DataExportPackageOperatorReader : IDataExportPackageOperatorReader
{
    private readonly PlatformDbContext _db;

    public DataExportPackageOperatorReader(PlatformDbContext db) => _db = db;

    // Separate round trips rather than a join, for the reason PrivacyRequestRepository.GetQueueAsync gives:
    // the ids and enums are value-converted and a projected join over them does not translate. The email
    // comes from AspNetUsers, which this same DbContext owns; a missing user leaves a null email rather
    // than dropping the row, because a package whose account is gone is still one the operator must see.
    public async Task<IReadOnlyList<DataExportPackageOperatorRow>> GetAsync(
        DateTimeOffset deliveredSince, int limit, CancellationToken cancellationToken)
    {
        var packages = await _db.DataExportPackages.AsNoTracking()
            .Where(p => p.Status != DataExportPackageStatus.Delivered || p.DeliveredAtUtc >= deliveredSince)
            .OrderByDescending(p => p.RequestedAtUtc).ThenByDescending(p => p.Id) // #11449 — the cut at `limit` keeps one set
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (packages.Count == 0)
            return [];

        var requestIds = packages.Select(p => p.PrivacyRequestId).Distinct().ToList();
        var openRequests = (await _db.PrivacyRequests.AsNoTracking()
                .Where(r => requestIds.Contains(r.Id) && r.Status == PrivacyRequestStatus.Requested)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .Select(r => r.Id)
            .ToHashSet();

        var actorIds = packages.Select(p => p.ActorId.Value).Distinct().ToList();
        var emails = (await _db.Users.AsNoTracking()
                .Where(u => actorIds.Contains(u.Id))
                .Select(u => new { u.Id, u.Email })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(u => u.Id, u => u.Email);

        return
        [
            .. packages.Select(p => new DataExportPackageOperatorRow(
                p.Id.Value,
                p.PrivacyRequestId.Value,
                emails.GetValueOrDefault(p.ActorId.Value),
                p.Status,
                openRequests.Contains(p.PrivacyRequestId),
                p.RequestedAtUtc,
                p.BuiltAtUtc,
                p.DeliveredAtUtc,
                p.FailureReason,
                p.DeliveryLink?.UseCount,
                p.DeliveryLink?.MaxUses)),
        ];
    }
}
