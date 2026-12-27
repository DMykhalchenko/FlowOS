// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// The platform administrators were told about this request — record when, so the sweep that finds
/// untold requests stops finding this one for a while (#3915).
/// </summary>
/// <remarks>
/// Written only after a notification was actually requested for at least one administrator. Recording the
/// attempt rather than the outcome would mark a request "told" when the room was empty, which is the
/// exact failure the sweep exists to catch.
/// </remarks>
public sealed record MarkPrivacyRequestAlertedCommand(PrivacyRequestId RequestId, DateTimeOffset AlertedAtUtc);

public sealed class MarkPrivacyRequestAlertedHandler
{
    private readonly IPrivacyRequestRepository _repository;

    public MarkPrivacyRequestAlertedHandler(IPrivacyRequestRepository repository) => _repository = repository;

    public Task HandleAsync(MarkPrivacyRequestAlertedCommand command, CancellationToken cancellationToken)
        => PrivacyRequestConflict.RunAsync(async () =>
        {
            var request = await _repository.FindByIdAsync(command.RequestId, cancellationToken).ConfigureAwait(false);

            // Nothing to stamp is not an error here, unlike in ResolvePrivacyRequestHandler where a missing
            // row means an operator acted on something that is gone. This runs from an outbox consumer and a
            // background sweep, and a row deleted under either of them is a state to leave alone, not to
            // raise: throwing would jam the outbox row's retries on a request that no longer exists.
            if (request is null)
                return;

            request.MarkAdministratorsAlerted(command.AlertedAtUtc);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        });
}
