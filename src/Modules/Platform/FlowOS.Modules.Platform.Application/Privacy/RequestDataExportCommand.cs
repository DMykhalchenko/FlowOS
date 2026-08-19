// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

public sealed record RequestDataExportCommand(PlatformActorId ActorId);

public sealed class RequestDataExportHandler
{
    private readonly IPrivacyRequestRepository _repository;
    public RequestDataExportHandler(IPrivacyRequestRepository repository) => _repository = repository;

    public async Task HandleAsync(RequestDataExportCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindOpenRequestAsync(command.ActorId, PrivacyRequestType.DataExport, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            throw new InvalidOperationException("privacy.request_already_pending");

        var request = PrivacyRequest.Request(command.ActorId, PrivacyRequestType.DataExport, DateTimeOffset.UtcNow);
        await _repository.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
