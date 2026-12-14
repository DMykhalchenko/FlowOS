using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

public sealed class GetBookingByIdQueryTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly ClientId Client = ClientId.New();
    private static readonly SlotId Slot = SlotId.New();

    [Fact]
    public async Task Returns_Booking_With_Client_When_Exists()
    {
        var repo = new FakeBookingRepository();
        var created = await new CreateBookingHandler(repo).HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)) { Author = BookingAuthor.Person }, CancellationToken.None);

        var dto = await new GetBookingByIdQueryHandler(repo).HandleAsync(
            new GetBookingByIdQuery(Tenant, new BookingId(created.Id)), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal(created.Id, dto!.Id);
        Assert.Equal(Client.Value, dto.ClientId);
    }

    [Fact]
    public async Task Returns_Null_When_Missing()
    {
        var repo = new FakeBookingRepository();

        var dto = await new GetBookingByIdQueryHandler(repo).HandleAsync(
            new GetBookingByIdQuery(Tenant, new BookingId(Guid.NewGuid())), CancellationToken.None);

        Assert.Null(dto);
    }
}
