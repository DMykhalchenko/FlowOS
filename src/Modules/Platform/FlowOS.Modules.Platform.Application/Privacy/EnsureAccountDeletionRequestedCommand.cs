// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

public sealed record EnsureAccountDeletionRequestedCommand(PlatformActorId ActorId);

/// <summary>
/// #3855 — the IDEMPOTENT sibling of <see cref="RequestAccountDeletionHandler"/>, for the Meta
/// data-deletion callback.
///
/// The two differ only in what a second request means, and that difference is the whole reason this
/// exists. For a person clicking «Видалити акаунт» twice, the second click is a mistake worth reporting
/// (<c>privacy.request_already_pending</c>) — they should see that the first one is already in flight.
/// For Meta it is not a mistake: Meta RETRIES a delivery it did not get a clean response to, and an
/// error on the retry would be read as "the deletion did not happen" for a request that has in fact
/// been recorded. Worse, it would keep retrying.
///
/// So a repeat returns the EXISTING request's id rather than throwing, which also keeps the
/// confirmation code stable — the person can return to the status URL they were given the first time
/// and still find their request.
/// </summary>
public sealed class EnsureAccountDeletionRequestedHandler
{
    private readonly IPrivacyRequestRepository _repository;

    public EnsureAccountDeletionRequestedHandler(IPrivacyRequestRepository repository) => _repository = repository;

    public async Task<PrivacyRequestId> HandleAsync(
        EnsureAccountDeletionRequestedCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository
            .FindOpenRequestAsync(command.ActorId, PrivacyRequestType.AccountDeletion, cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
            return existing.Id;

        var request = PrivacyRequest.Request(command.ActorId, PrivacyRequestType.AccountDeletion, DateTimeOffset.UtcNow);
        await _repository.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return request.Id;
    }
}
