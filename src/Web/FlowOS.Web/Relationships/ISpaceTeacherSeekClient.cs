// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// ADR-0014: each operation resolves its handler from a fresh child scope.
public sealed class SpaceTeacherSeekClient : ISpaceTeacherSeekClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SpaceTeacherSeekClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<TeacherSeekRequestDto>> GetOpenAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetOpenTeacherSeekRequestsForSpaceHandler>()
            .HandleAsync(new GetOpenTeacherSeekRequestsForSpaceQuery(actor, space), cancellationToken).ConfigureAwait(false);
    }

    public async Task<TeacherSeekRequestId> PublishAsync(
        PlatformActorId actor, TenantId space, string discipline, SeekWhen when, SessionFormat format, TeacherSeekArrangement arrangement,
        int? demandCount, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PublishTeacherSeekRequestHandler>()
            .HandleAsync(new PublishTeacherSeekRequestCommand(space, actor, discipline, when, format, arrangement, demandCount), cancellationToken).ConfigureAwait(false);
    }

    public async Task ChangeAsync(
        PlatformActorId actor, TenantId space, TeacherSeekRequestId request, SeekWhen when, SessionFormat format, TeacherSeekArrangement arrangement,
        int? demandCount, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ChangeTeacherSeekRequestHandler>()
            .HandleAsync(new ChangeTeacherSeekRequestCommand(actor, space, request, when, format, arrangement, demandCount), cancellationToken).ConfigureAwait(false);
    }

    public async Task RenewAsync(PlatformActorId actor, TenantId space, TeacherSeekRequestId request, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RenewTeacherSeekRequestHandler>()
            .HandleAsync(new RenewTeacherSeekRequestCommand(actor, space, request), cancellationToken).ConfigureAwait(false);
    }

    public async Task WithdrawAsync(PlatformActorId actor, TenantId space, TeacherSeekRequestId request, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<WithdrawTeacherSeekRequestHandler>()
            .HandleAsync(new WithdrawTeacherSeekRequestCommand(actor, space, request), cancellationToken).ConfigureAwait(false);
    }
}
