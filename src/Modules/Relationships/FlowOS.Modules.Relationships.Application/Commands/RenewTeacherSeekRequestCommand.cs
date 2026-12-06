// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record RenewTeacherSeekRequestCommand(PlatformActorId Actor, TenantId TenantId, TeacherSeekRequestId RequestId);

// «Подовжити» (D52-X63c, board LeadersSeek): another 30 days from now. A request of another space reads as not found.
public sealed class RenewTeacherSeekRequestHandler
{
    private readonly ISpaceAuthority _authority;
    private readonly ITeacherSeekRepository _requests;
    private readonly TimeProvider _clock;

    public RenewTeacherSeekRequestHandler(ISpaceAuthority authority, ITeacherSeekRepository requests, TimeProvider clock)
    {
        _authority = authority;
        _requests = requests;
        _clock = clock;
    }

    public async Task HandleAsync(RenewTeacherSeekRequestCommand command, CancellationToken cancellationToken)
    {
        await TeacherSeekAuthority.EnsureAsync(_authority, command.Actor, command.TenantId, cancellationToken).ConfigureAwait(false);
        var request = await _requests.FindRequestAsync(command.TenantId, command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Relationships.TeacherSeekNotFound);

        request.Renew(_clock.GetUtcNow());
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
