// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.BuildingBlocks.Application.Feeds;

namespace FlowOS.Modules.Practitioner.Application.Feeds;

public sealed class RegeneratePractitionerFeedTokenHandler
{
    private readonly IPractitionerFeedTokenRepository _repository;
    private readonly IFeedTokenGenerator _tokenGenerator;

    public RegeneratePractitionerFeedTokenHandler(IPractitionerFeedTokenRepository repository, IFeedTokenGenerator tokenGenerator)
    {
        _repository = repository;
        _tokenGenerator = tokenGenerator;
    }

    public async Task<PractitionerFeedTokenResult> HandleAsync(RegeneratePractitionerFeedTokenCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindAsync(command.ActorId, command.Kind, cancellationToken);
        if (existing is null || !existing.IsActive)
            return new PractitionerFeedTokenResult(false, null, "practitioner_feed_token.cannot_rotate_disabled");

        existing.Rotate(_tokenGenerator.Generate(), DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken);
        return new PractitionerFeedTokenResult(true, existing.TokenValue.Value, null);
    }
}
