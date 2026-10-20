// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class SlotHostingRequestRepository : ISlotHostingRequestRepository
{
    private readonly SchedulingDbContext _db;

    public SlotHostingRequestRepository(SchedulingDbContext db) => _db = db;

    public Task<SlotHostingRequest?> FindAsync(TenantId studioTenant, SlotHostingRequestId id, CancellationToken cancellationToken)
        => _db.SlotHostingRequests.FirstOrDefaultAsync(r => r.Id == id && r.TenantId == studioTenant, cancellationToken);

    public async Task<IReadOnlyList<SlotHostingRequest>> ListForStudioAsync(TenantId studioTenant, CancellationToken cancellationToken)
        => await _db.SlotHostingRequests
            .Where(r => r.TenantId == studioTenant)
            .OrderByDescending(r => r.RequestedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    // Matches on the actor alone: a request's requester is a person, and the list crosses tenants on purpose.
    public async Task<IReadOnlyList<SlotHostingRequest>> ListForRequesterAsync(PlatformActorId requesterActorId, CancellationToken cancellationToken)
        => await _db.SlotHostingRequests
            .Where(r => r.RequesterActorId == requesterActorId)
            .OrderByDescending(r => r.RequestedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    // ResponseDeadlineUtc equals ProposedRange.StartUtc by construction (kept as its own column), so matching it
    // is matching the proposed start — and reads a plain column rather than a complex-property member in the
    // predicate.
    public Task<SlotHostingRequest?> FindActivePendingAsync(
        TenantId studioTenant, PlatformActorId requesterActorId, DateTimeOffset proposedStartUtc, CancellationToken cancellationToken)
        => _db.SlotHostingRequests.FirstOrDefaultAsync(
            r => r.TenantId == studioTenant
                && r.RequesterActorId == requesterActorId
                && r.Status == SlotHostingStatus.Pending
                && r.ResponseDeadlineUtc == proposedStartUtc,
            cancellationToken);

    public async Task<IReadOnlyList<SlotHostingRequest>> GetDuePendingAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        => await _db.SlotHostingRequests
            .Where(r => r.Status == SlotHostingStatus.Pending && r.ResponseDeadlineUtc <= now)
            .OrderBy(r => r.ResponseDeadlineUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddAsync(SlotHostingRequest request, CancellationToken cancellationToken)
    {
        _db.SlotHostingRequests.Add(request);
        return Task.CompletedTask;
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
        => await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
}
