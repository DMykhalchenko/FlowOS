// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

// #5356 — arms a pending signing request with the instrument the signer chose, moving it into
// AwaitingSignature. The one and only caller of DocumentSigningRequest.BeginSigningSession.
public sealed record StartSigningSessionCommand(DocumentSigningRequestId RequestId, SignatureProvider Provider);

public sealed class StartSigningSessionHandler
{
    private readonly IDocumentSigningRequestRepository _requests;

    public StartSigningSessionHandler(IDocumentSigningRequestRepository requests)
    {
        _requests = requests;
    }

    public async Task HandleAsync(StartSigningSessionCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var request = await _requests.FindByIdAsync(command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("platform.signing.request_not_found");

        request.BeginSigningSession(command.Provider, now);

        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
