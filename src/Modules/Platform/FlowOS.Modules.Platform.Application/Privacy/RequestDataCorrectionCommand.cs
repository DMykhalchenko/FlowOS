// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

// DEC-303 item 1 (#10541): the third kind of privacy request. A person asks that something recorded about them be corrected; the operator answers it in the
// queue through the same resolve form as the other two, with a note. At most one open correction per person, like the two before it (INV-PRIV-001).
public sealed record RequestDataCorrectionCommand(PlatformActorId ActorId);

public sealed class RequestDataCorrectionHandler
{
    private readonly IPrivacyRequestRepository _repository;
    private readonly TimeProvider _time;

    public RequestDataCorrectionHandler(IPrivacyRequestRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task HandleAsync(RequestDataCorrectionCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindOpenRequestAsync(command.ActorId, PrivacyRequestType.DataCorrection, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            throw new InvalidOperationException("privacy.request_already_pending");

        var request = PrivacyRequest.Request(command.ActorId, PrivacyRequestType.DataCorrection, _time.GetUtcNow());
        await _repository.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
