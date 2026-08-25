// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
namespace FlowOS.Modules.Practitioner.Application.Feeds;

public sealed class GetPractitionerFeedTokenForActorHandler
{
    private readonly IPractitionerFeedTokenRepository _repository;

    public GetPractitionerFeedTokenForActorHandler(IPractitionerFeedTokenRepository repository) => _repository = repository;

    public async Task<PractitionerFeedTokenStatusDto> HandleAsync(GetPractitionerFeedTokenForActorQuery query, CancellationToken cancellationToken)
    {
        var token = await _repository.FindAsync(query.ActorId, query.Kind, cancellationToken);
        if (token is null || !token.IsActive)
            return new PractitionerFeedTokenStatusDto(false, null, null, null);

        return new PractitionerFeedTokenStatusDto(true, token.TokenValue.Value, token.IssuedAt, token.RotatedAt);
    }
}
