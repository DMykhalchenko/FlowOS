using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

public sealed record GetMyPrivacyRequestsQuery(PlatformActorId ActorId);

public sealed record PrivacyRequestDto(Guid Id, string RequestType, string Status, DateTimeOffset RequestedAtUtc)
{
    public static PrivacyRequestDto From(PrivacyRequest r) =>
        new(r.Id.Value, r.RequestType.ToString(), r.Status.ToString(), r.RequestedAtUtc);
}

public sealed class GetMyPrivacyRequestsQueryHandler
{
    private readonly IPrivacyRequestRepository _repository;
    public GetMyPrivacyRequestsQueryHandler(IPrivacyRequestRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<PrivacyRequestDto>> HandleAsync(GetMyPrivacyRequestsQuery query, CancellationToken cancellationToken)
    {
        var requests = await _repository.GetAllByActorAsync(query.ActorId, cancellationToken).ConfigureAwait(false);
        return [.. requests.OrderByDescending(r => r.RequestedAtUtc).Select(PrivacyRequestDto.From)];
    }
}
