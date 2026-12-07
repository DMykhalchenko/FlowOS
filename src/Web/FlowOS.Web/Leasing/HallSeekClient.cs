// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

// #12320 layer 2 — the Web-layer reach into a teacher's own hall request (D52-X63b). Leasing holds the rules; every call resolves its handler from a
// fresh child scope (ADR-0014), because the sheet and the page under it read and write on the same circuit. The teacher is the SESSION's person,
// passed by the caller from the claims — never a value a form carries.
public interface IHallSeekClient
{
    Task<HallSeekRequestDto?> GetOwnAsync(PlatformActorId teacher, CancellationToken cancellationToken);

    Task<HallSeekRequestDto?> GetLatestAsync(PlatformActorId teacher, CancellationToken cancellationToken);

    Task PublishAsync(PublishHallSeekRequestCommand command, CancellationToken cancellationToken);

    Task WithdrawAsync(PlatformActorId teacher, CancellationToken cancellationToken);

    Task RenewAsync(PlatformActorId teacher, CancellationToken cancellationToken);
}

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
