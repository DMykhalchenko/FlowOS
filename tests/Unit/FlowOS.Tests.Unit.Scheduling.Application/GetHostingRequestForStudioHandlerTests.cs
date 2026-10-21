// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7431 S6d (board HostingRequest) — what the studio sees of a request addressed to it: the class asked for, who asks, and the halls it could give, each with whether it FITS the
// seats and is FREE in the window. Only the target studio's own tenant finds the request.
public sealed class GetHostingRequestForStudioHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow.AddMinutes(5);
    private static readonly DateTimeOffset Start = Now.AddDays(1);
    private static readonly DateTimeOffset End = Start.AddHours(1);

    private static async Task<(GetHostingRequestForStudioHandler Handler, SlotHostingRequestId Request, FakeScheduleSlotRepository Slots, Hall Big, Hall Small)> ArrangeAsync(int seats = 10)
    {
        var requests = new FakeSlotHostingRequestRepository();
        var halls = new FakeHallRepository();
        var big = Hall.Create(Studio, "Великий зал", 20);
        var small = Hall.Create(Studio, "Кімнатний зал", 6);
        await halls.AddAsync(big, CancellationToken.None);
        await halls.AddAsync(small, CancellationToken.None);
        var slots = new FakeScheduleSlotRepository();
        var sent = await new SendSlotHostingRequestHandler(requests, new FixedTimeProvider(Now))
            .HandleAsync(new SendSlotHostingRequestCommand(Studio, Teacher, "Вечірня віньяса", Start, End, seats, "Hatha"), CancellationToken.None);

        return (new GetHostingRequestForStudioHandler(requests, halls, slots), sent.Id, slots, big, small);
    }

    [Fact]
    public async Task TheTargetStudio_SeesTheRequest_WithItsClassAndRequester()
    {
        var (handler, request, _, _, _) = await ArrangeAsync();

        var dto = await handler.HandleAsync(new GetHostingRequestForStudioQuery(Studio, request), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal("Вечірня віньяса", dto!.Title);
        Assert.Equal(10, dto.Seats);
        Assert.Equal(Teacher, dto.RequesterActorId);
        Assert.Equal(SlotHostingStatus.Pending, dto.Status);
    }

    [Fact]
    public async Task AnotherStudio_FindsNothing()
    {
        var (handler, request, _, _, _) = await ArrangeAsync();

        Assert.Null(await handler.HandleAsync(new GetHostingRequestForStudioQuery(TenantId.New(), request), CancellationToken.None));
    }

    [Fact]
    public async Task EachHall_SaysWhetherItFitsTheSeats()
    {
        var (handler, request, _, big, small) = await ArrangeAsync(seats: 10);

        var dto = await handler.HandleAsync(new GetHostingRequestForStudioQuery(Studio, request), CancellationToken.None);

        Assert.True(dto!.Halls.Single(h => h.Id == big.Id).Fits);
        Assert.False(dto.Halls.Single(h => h.Id == small.Id).Fits);
    }

    [Fact]
    public async Task AHallWithALiveClassInTheWindow_IsNotFree_AndTheOtherIs()
    {
        var (handler, request, slots, big, small) = await ArrangeAsync();
        await slots.AddAsync(ScheduleSlot.Create(Studio, "Заняття студії", new(Start.AddMinutes(10), End.AddMinutes(-10)), 5, discipline: "Yin", hallId: big.Id), CancellationToken.None);

        var dto = await handler.HandleAsync(new GetHostingRequestForStudioQuery(Studio, request), CancellationToken.None);

        Assert.False(dto!.Halls.Single(h => h.Id == big.Id).IsFree);
        Assert.True(dto.Halls.Single(h => h.Id == small.Id).IsFree);
    }
}
