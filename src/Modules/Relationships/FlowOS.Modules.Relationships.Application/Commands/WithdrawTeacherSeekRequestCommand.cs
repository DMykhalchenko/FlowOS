// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record WithdrawTeacherSeekRequestCommand(TenantId TenantId, TeacherSeekRequestId RequestId);

// The space takes its request back (D52-X63c). A request of another space reads as not found.
public sealed class WithdrawTeacherSeekRequestHandler
{
    private readonly ITeacherSeekRepository _requests;
    private readonly TimeProvider _clock;

    public WithdrawTeacherSeekRequestHandler(ITeacherSeekRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task HandleAsync(WithdrawTeacherSeekRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindRequestAsync(command.TenantId, command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Relationships.TeacherSeekNotFound);

        request.Withdraw(_clock.GetUtcNow());
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
