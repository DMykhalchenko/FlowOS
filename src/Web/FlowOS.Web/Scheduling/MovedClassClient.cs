// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// #7347 / DEC-385 — the host's side of a class moved after an alarm: the form that chooses its new time opens with a suggestion (a week on, the same time, and whether its hall is
// free then) and saves the choice. A separate contract from IScheduleAdminClient, which many surfaces implement; resolved per operation from a fresh scope (ADR-0014).
// A studio's class carries its tenant; a class with no studio carries none and the practitioner who owns it (checked in the handler, one answer for «no such class» and «not yours»).
public interface IMovedClassClient
{
    Task<NewTimeSuggestionDto> SuggestNewTimeAsync(TenantId? tenantId, Guid slotId, PlatformActorId? actorId, CancellationToken cancellationToken);

    Task<ScheduleSlotDto> ChooseNewTimeAsync(TenantId? tenantId, Guid slotId, DateTimeOffset startUtc, DateTimeOffset endUtc, PlatformActorId? actorId, CancellationToken cancellationToken);
}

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
