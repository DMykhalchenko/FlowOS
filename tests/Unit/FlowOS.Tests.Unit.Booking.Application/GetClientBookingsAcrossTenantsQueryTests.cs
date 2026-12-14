using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

// #5622 — the card-facing payment mark needs to tell a membership-drawn seat apart from a money one
// without asking Payments at all, so TenantScopedBookingDto must carry MembershipId through unchanged.
public sealed class GetClientBookingsAcrossTenantsQueryTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly ClientId Client = ClientId.New();
    private static readonly SlotId Slot = SlotId.New();

    [Fact]
    public async Task Booking_DrawnFromAMembership_CarriesMembershipIdThrough()
    {
        var repo = new FakeBookingRepository();
        var membershipId = Guid.NewGuid();
        await new CreateBookingHandler(repo).HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false,
                BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1),
                MembershipId: membershipId)
            { Author = BookingAuthor.Person },
            CancellationToken.None);

        var result = await new GetClientBookingsAcrossTenantsQueryHandler(repo).HandleAsync(
            new GetClientBookingsAcrossTenantsQuery(Client), CancellationToken.None);

        Assert.Equal(membershipId, Assert.Single(result).MembershipId);
    }

    [Fact]
    public async Task Booking_PaidInMoney_CarriesNoMembershipId()
    {
        var repo = new FakeBookingRepository();
        await new CreateBookingHandler(repo).HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false,
                BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1))
            { Author = BookingAuthor.Person },
            CancellationToken.None);

        var result = await new GetClientBookingsAcrossTenantsQueryHandler(repo).HandleAsync(
            new GetClientBookingsAcrossTenantsQuery(Client), CancellationToken.None);

        Assert.Null(Assert.Single(result).MembershipId);
    }
}
