// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

// #6037 — moves a request back to AwaitingSignature after a failed verification so the signer can upload
// again, on the same Provider, without opening a new request. The one and only caller of
// DocumentSigningRequest.Retry; refuses once the attempt budget is exhausted, same as the aggregate does.
public sealed record RetrySigningCommand(DocumentSigningRequestId RequestId);

public sealed class RetrySigningHandler
{
    private readonly IDocumentSigningRequestRepository _requests;

    public RetrySigningHandler(IDocumentSigningRequestRepository requests)
    {
        _requests = requests;
    }

    public async Task HandleAsync(RetrySigningCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var request = await _requests.FindByIdAsync(command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("platform.signing.request_not_found");

        request.Retry(now);

        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
