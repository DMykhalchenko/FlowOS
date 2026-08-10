using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

public interface IPrivacyRequestRepository
{
    Task<PrivacyRequest?> FindOpenRequestAsync(PlatformActorId actorId, PrivacyRequestType requestType, CancellationToken cancellationToken);

    // #3855 — the Meta data-deletion callback hands the person back a confirmation code and a status URL,
    // and whoever opens that URL is ANONYMOUS: they may hold no FlowOS credential at all, having only ever
    // signed in through Facebook. So the status lookup is by request id, not by actor.
    Task<PrivacyRequest?> FindByIdAsync(PrivacyRequestId id, CancellationToken cancellationToken);
    Task<IReadOnlyList<PrivacyRequest>> GetAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task AddAsync(PrivacyRequest request, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
