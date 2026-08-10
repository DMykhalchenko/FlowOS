using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Privacy;

public sealed class PrivacyRequestRepository : IPrivacyRequestRepository
{
    private readonly PlatformDbContext _db;
    public PrivacyRequestRepository(PlatformDbContext db) => _db = db;

    public Task<PrivacyRequest?> FindOpenRequestAsync(PlatformActorId actorId, PrivacyRequestType requestType, CancellationToken cancellationToken)
        => _db.PrivacyRequests.FirstOrDefaultAsync(
            r => r.ActorId == actorId && r.RequestType == requestType && r.Status == PrivacyRequestStatus.Requested,
            cancellationToken);

    public Task<PrivacyRequest?> FindByIdAsync(PrivacyRequestId id, CancellationToken cancellationToken)
        => _db.PrivacyRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PrivacyRequest>> GetAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.PrivacyRequests.Where(r => r.ActorId == actorId).ToListAsync(cancellationToken);

    public Task AddAsync(PrivacyRequest request, CancellationToken cancellationToken)
    {
        _db.PrivacyRequests.Add(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
