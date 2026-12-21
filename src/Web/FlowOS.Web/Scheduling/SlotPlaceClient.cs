// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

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

    public async Task<ScheduleSlotDto> SetMeetingLinkAsync(
        TenantId? tenantId, ScheduleSlotId slotId, PlatformActorId? requestingActorId, string meetingLink, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetSlotMeetingLinkHandler>();
        return await handler.HandleAsync(new SetSlotMeetingLinkCommand(tenantId, slotId, meetingLink, requestingActorId), cancellationToken).ConfigureAwait(false);
    }
}
