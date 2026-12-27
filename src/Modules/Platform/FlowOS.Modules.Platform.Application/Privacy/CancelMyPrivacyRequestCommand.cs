// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// The person withdraws their own account-deletion request (DEC-326, D38-D2) — only before the spaces are notified, which the aggregate
/// decides. The request must be theirs: another person's id answers «not found», never «not yours».
/// </summary>
public sealed record CancelMyPrivacyRequestCommand(PlatformActorId ActorId, PrivacyRequestId RequestId);

public sealed class CancelMyPrivacyRequestHandler(IPrivacyRequestRepository repository, TimeProvider clock)
{
    public Task HandleAsync(CancelMyPrivacyRequestCommand command, CancellationToken cancellationToken)
        => PrivacyRequestConflict.RunAsync(async () =>
        {
            var request = await repository.FindByIdAsync(command.RequestId, cancellationToken).ConfigureAwait(false);
            if (request is null || request.ActorId != command.ActorId)
                throw new InvalidOperationException("privacy.request_not_found");

            request.Cancel(clock.GetUtcNow());
            await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        });
}
