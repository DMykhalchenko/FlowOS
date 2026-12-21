// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

public sealed class HallSeekClient : IHallSeekClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public HallSeekClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<HallSeekRequestDto?> GetOwnAsync(PlatformActorId teacher, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetOwnHallSeekRequestHandler>()
            .HandleAsync(new GetOwnHallSeekRequestQuery(teacher), cancellationToken).ConfigureAwait(false);
    }

    public async Task<HallSeekRequestDto?> GetLatestAsync(PlatformActorId teacher, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetOwnHallSeekRequestHandler>()
            .LatestAsync(new GetOwnHallSeekRequestQuery(teacher), cancellationToken).ConfigureAwait(false);
    }

    public async Task PublishAsync(PublishHallSeekRequestCommand command, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PublishHallSeekRequestHandler>().HandleAsync(command, cancellationToken).ConfigureAwait(false);
    }

    public async Task WithdrawAsync(PlatformActorId teacher, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<WithdrawHallSeekRequestHandler>()
            .HandleAsync(new WithdrawHallSeekRequestCommand(teacher), cancellationToken).ConfigureAwait(false);
    }

    public async Task RenewAsync(PlatformActorId teacher, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RenewHallSeekRequestHandler>()
            .HandleAsync(new RenewHallSeekRequestCommand(teacher), cancellationToken).ConfigureAwait(false);
    }
}
