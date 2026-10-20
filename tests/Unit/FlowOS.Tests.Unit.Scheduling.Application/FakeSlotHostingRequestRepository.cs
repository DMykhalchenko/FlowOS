using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Scheduling.Application;

internal sealed class FakeSlotHostingRequestRepository : ISlotHostingRequestRepository
{
    private readonly List<SlotHostingRequest> _store = [];

    public IReadOnlyList<SlotHostingRequest> Store => _store;
    public int SaveCount { get; private set; }

    public Task<SlotHostingRequest?> FindAsync(TenantId studioTenant, SlotHostingRequestId id, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(r => r.Id == id && r.TenantId == studioTenant));

    public Task<IReadOnlyList<SlotHostingRequest>> ListForStudioAsync(TenantId studioTenant, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SlotHostingRequest>>(
            _store.Where(r => r.TenantId == studioTenant).OrderByDescending(r => r.RequestedAt).ToList());

    public Task<IReadOnlyList<SlotHostingRequest>> ListForRequesterAsync(PlatformActorId requesterActorId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SlotHostingRequest>>(
            _store.Where(r => r.RequesterActorId == requesterActorId).OrderByDescending(r => r.RequestedAt).ToList());

    public Task<SlotHostingRequest?> FindActivePendingAsync(
        TenantId studioTenant, PlatformActorId requesterActorId, DateTimeOffset proposedStartUtc, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(r =>
            r.TenantId == studioTenant
            && r.RequesterActorId == requesterActorId
            && r.Status == SlotHostingStatus.Pending
            && r.ResponseDeadlineUtc == proposedStartUtc));

    public Task<IReadOnlyList<SlotHostingRequest>> GetDuePendingAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SlotHostingRequest>>(
            _store.Where(r => r.Status == SlotHostingStatus.Pending && r.ResponseDeadlineUtc <= now)
                .OrderBy(r => r.ResponseDeadlineUtc)
                .Take(batchSize)
                .ToList());

    public Task AddAsync(SlotHostingRequest request, CancellationToken cancellationToken)
    {
        _store.Add(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
