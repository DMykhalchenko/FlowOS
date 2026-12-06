// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record ChangeTeacherSeekRequestCommand(
    PlatformActorId Actor,
    TenantId TenantId,
    TeacherSeekRequestId RequestId,
    SeekWhen When,
    SessionFormat Format,
    TeacherSeekArrangement Arrangement,
    int? DemandCount);

// «Змінити» (D52-X63c, board LeadersSeek). A request of another space reads as not found.
public sealed class ChangeTeacherSeekRequestHandler
{
    private readonly ISpaceAuthority _authority;
    private readonly ITeacherSeekRepository _requests;
    private readonly TimeProvider _clock;

    public ChangeTeacherSeekRequestHandler(ISpaceAuthority authority, ITeacherSeekRepository requests, TimeProvider clock)
    {
        _authority = authority;
        _requests = requests;
        _clock = clock;
    }

    public async Task HandleAsync(ChangeTeacherSeekRequestCommand command, CancellationToken cancellationToken)
    {
        await TeacherSeekAuthority.EnsureAsync(_authority, command.Actor, command.TenantId, cancellationToken).ConfigureAwait(false);
        var request = await _requests.FindRequestAsync(command.TenantId, command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Relationships.TeacherSeekNotFound);

        request.Change(command.When, command.Format, command.Arrangement, command.DemandCount, _clock.GetUtcNow());
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
