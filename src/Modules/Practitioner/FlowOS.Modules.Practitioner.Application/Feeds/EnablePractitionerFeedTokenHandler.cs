// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.BuildingBlocks.Application.Feeds;
using FlowOS.Modules.Practitioner.Domain.Feeds;

namespace FlowOS.Modules.Practitioner.Application.Feeds;

public sealed class EnablePractitionerFeedTokenHandler
{
    private readonly IPractitionerFeedTokenRepository _repository;
    private readonly IFeedTokenGenerator _tokenGenerator;

    public EnablePractitionerFeedTokenHandler(IPractitionerFeedTokenRepository repository, IFeedTokenGenerator tokenGenerator)
    {
        _repository = repository;
        _tokenGenerator = tokenGenerator;
    }

    public async Task<PractitionerFeedTokenResult> HandleAsync(EnablePractitionerFeedTokenCommand command, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var existing = await _repository.FindAsync(command.ActorId, command.Kind, cancellationToken);

        if (existing is null)
        {
            var token = PractitionerFeedToken.Issue(command.ActorId, command.Kind, _tokenGenerator.Generate(), now);
            await _repository.AddAsync(token, cancellationToken);
            await _repository.SaveChangesAsync(cancellationToken);
            return new PractitionerFeedTokenResult(true, token.TokenValue.Value, null);
        }

        if (existing.IsActive)
            return new PractitionerFeedTokenResult(false, null, "practitioner_feed_token.already_active");

        existing.Reactivate(_tokenGenerator.Generate(), now);
        await _repository.SaveChangesAsync(cancellationToken);
        return new PractitionerFeedTokenResult(true, existing.TokenValue.Value, null);
    }
}
