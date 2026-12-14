// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

// #12829 — the handler writes down the author its caller stated; the doors that are always the host's say so themselves.
public sealed class BookingAuthorHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Start = new(2099, 1, 7, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeBookingRepository _repo = new();

    [Theory]
    [InlineData(BookingAuthor.Person)]
    [InlineData(BookingAuthor.Host)]
    public async Task StudioBooking(BookingAuthor author)
    {
        var dto = await new CreateBookingHandler(_repo).HandleAsync(
            new CreateBookingCommand(Tenant, new ClientId(Guid.NewGuid()), SlotId.New(), 10, false, false, Start, true) { Author = author }, CancellationToken.None);

        var stored = await _repo.FindAsync(new BookingId(dto.Id), Tenant, CancellationToken.None);
        Assert.Equal(author, stored!.Author);
    }

    [Theory]
    [InlineData(BookingAuthor.Person)]
    [InlineData(BookingAuthor.Host)]
    public async Task VenuelessBooking(BookingAuthor author)
    {
        var actor = PlatformActorId.New();

        await new CreateVenuelessBookingHandler(_repo).HandleAsync(
            new CreateVenuelessBookingCommand(actor, SlotId.New(), 5, false, Start, true) { Author = author }, CancellationToken.None);

        Assert.Equal(author, Assert.Single(await _repo.FindByActorSubjectAsync(actor, CancellationToken.None)).Author);
    }

    [Theory]
    [InlineData(BookingAuthor.Person)]
    [InlineData(BookingAuthor.Host)]
    public async Task HallBooking(BookingAuthor author)
    {
        var actor = PlatformActorId.New();

        await new CreateBookingForActorOnTenantSlotHandler(_repo).HandleAsync(
            new CreateBookingForActorOnTenantSlotCommand(actor, Tenant, SlotId.New(), 5, true, false, Start, true) { Author = author }, CancellationToken.None);

        Assert.Equal(author, Assert.Single(await _repo.FindByActorSubjectAsync(actor, CancellationToken.None)).Author);
    }
}
