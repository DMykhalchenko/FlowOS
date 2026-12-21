// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

public sealed class MovedClassClient : IMovedClassClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;

    public MovedClassClient(IServiceScopeFactory scopeFactory, TimeProvider clock)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
    }

    public async Task<NewTimeSuggestionDto> SuggestNewTimeAsync(TenantId? tenantId, Guid slotId, PlatformActorId? actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SuggestNewTimeHandler>();
        return await handler
            .HandleAsync(new SuggestNewTimeQuery(tenantId, new ScheduleSlotId(slotId), _clock.GetUtcNow(), actorId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ScheduleSlotDto> ChooseNewTimeAsync(
        TenantId? tenantId, Guid slotId, DateTimeOffset startUtc, DateTimeOffset endUtc, PlatformActorId? actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ChooseNewTimeHandler>();
        return await handler
            .HandleAsync(new ChooseNewTimeCommand(tenantId, new ScheduleSlotId(slotId), new TimeRange(startUtc, endUtc), actorId), cancellationToken)
            .ConfigureAwait(false);
    }
}
