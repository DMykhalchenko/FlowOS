// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// The platform administrators were escalated to about this request — record when, so the escalation
/// never fires a second time for it (#4621).
/// </summary>
/// <remarks>
/// Written only after a notification was actually requested for at least one administrator, on the same
/// reasoning as <see cref="MarkPrivacyRequestAlertedCommand"/>: an escalation into an empty room must
/// leave the request escalatable, or the one message that exists to be heard before the deadline is spent
/// on nobody.
/// </remarks>
public sealed record MarkPrivacyRequestEscalatedCommand(PrivacyRequestId RequestId, DateTimeOffset EscalatedAtUtc);

public sealed class MarkPrivacyRequestEscalatedHandler
{
    private readonly IPrivacyRequestRepository _repository;

    public MarkPrivacyRequestEscalatedHandler(IPrivacyRequestRepository repository) => _repository = repository;

    public Task HandleAsync(MarkPrivacyRequestEscalatedCommand command, CancellationToken cancellationToken)
        => PrivacyRequestConflict.RunAsync(async () =>
        {
            var request = await _repository.FindByIdAsync(command.RequestId, cancellationToken).ConfigureAwait(false);

            // A row deleted under the sweep is a state to leave alone, not to raise — same as the alerted twin.
            if (request is null)
                return;

            request.MarkEscalated(command.EscalatedAtUtc);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        });
}
