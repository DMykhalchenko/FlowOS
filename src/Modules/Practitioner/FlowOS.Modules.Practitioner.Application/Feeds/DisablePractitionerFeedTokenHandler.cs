// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
namespace FlowOS.Modules.Practitioner.Application.Feeds;

public sealed class DisablePractitionerFeedTokenHandler
{
    private readonly IPractitionerFeedTokenRepository _repository;

    public DisablePractitionerFeedTokenHandler(IPractitionerFeedTokenRepository repository) => _repository = repository;

    public async Task DisableAsync(DisablePractitionerFeedTokenCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindAsync(command.ActorId, command.Kind, cancellationToken);
        if (existing is null)
            return;

        existing.Disable(DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken);
    }
}
