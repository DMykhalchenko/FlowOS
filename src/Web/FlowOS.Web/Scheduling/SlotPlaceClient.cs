// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// #8950 layer 2 — the place of a class with no studio that already exists (INV-SCH-020). The surfaces that call it are the next layers: the action item
// «додайте адресу заняття» (3/4) and the «Де» step of the event wizard (4/4). A separate small client rather than a member of IScheduleAdminClient, which
// every component test fakes by hand.
public interface ISlotPlaceClient
{
    Task<ScheduleSlotDto> SetPlaceAsync(ScheduleSlotId slotId, PlatformActorId requestingActorId, string? location, GeoCoordinates? geoLocation, CancellationToken cancellationToken);
}

public sealed class SlotPlaceClient : ISlotPlaceClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SlotPlaceClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<ScheduleSlotDto> SetPlaceAsync(
        ScheduleSlotId slotId, PlatformActorId requestingActorId, string? location, GeoCoordinates? geoLocation, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetSlotPlaceHandler>();
        return await handler.HandleAsync(new SetSlotPlaceCommand(slotId, requestingActorId, location, geoLocation), cancellationToken).ConfigureAwait(false);
    }
}
