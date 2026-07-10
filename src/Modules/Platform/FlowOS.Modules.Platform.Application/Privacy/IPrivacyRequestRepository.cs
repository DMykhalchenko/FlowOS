using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

public interface IPrivacyRequestRepository
{
    Task<PrivacyRequest?> FindOpenRequestAsync(PlatformActorId actorId, PrivacyRequestType requestType, CancellationToken cancellationToken);
    Task<IReadOnlyList<PrivacyRequest>> GetAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task AddAsync(PrivacyRequest request, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
