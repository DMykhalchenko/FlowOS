using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #9046 layer 3 — a guest's booking is found by its personal link token and by nothing else.
public sealed class BookingPersonalLinkHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 12, 9, 0, 0, TimeSpan.Zero);

    private static async Task<(FakeBookingRepository Repo, BookingAggregate Booking)> ABookingAsync()
    {
        var repo = new FakeBookingRepository();
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, Now);
        await repo.AddAsync(booking, CancellationToken.None);
        return (repo, booking);
    }

    [Fact]
    public async Task TheIssuedToken_FindsTheBooking_AndTheBookingKeepsOnlyItsHash()
    {
        var (repo, booking) = await ABookingAsync();

        var token = await new IssueBookingPersonalLinkHandler(repo)
            .HandleAsync(new IssueBookingPersonalLinkCommand(booking.TenantId, booking.Id), CancellationToken.None);

        Assert.NotEqual(token, booking.PersonalLinkHash);
        Assert.Equal(BookingPersonalLink.Hash(token), booking.PersonalLinkHash);
        var view = await new GetBookingByPersonalLinkHandler(repo)
            .HandleAsync(new GetBookingByPersonalLinkQuery(token), CancellationToken.None);
        Assert.NotNull(view);
        Assert.Equal(booking.Id, view.BookingId);
        Assert.Equal(booking.TenantId, view.TenantId);
        Assert.Equal(booking.SlotId, view.SlotId);
        Assert.False(view.IsCancelled);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-token")]
    public async Task AnyOtherText_FindsNothing(string text)
    {
        var (repo, booking) = await ABookingAsync();
        await new IssueBookingPersonalLinkHandler(repo)
            .HandleAsync(new IssueBookingPersonalLinkCommand(booking.TenantId, booking.Id), CancellationToken.None);

        var view = await new GetBookingByPersonalLinkHandler(repo)
            .HandleAsync(new GetBookingByPersonalLinkQuery(text), CancellationToken.None);

        Assert.Null(view);
    }

    // #10533 — the link for a message never retires one the person already holds.
    [Fact]
    public async Task HandleIfNone_GivesALinkOnce_AndNothingAfter()
    {
        var (repo, booking) = await ABookingAsync();
        var issue = new IssueBookingPersonalLinkHandler(repo);
        var command = new IssueBookingPersonalLinkCommand(booking.TenantId, booking.Id);

        var first = await issue.HandleIfNoneAsync(command, CancellationToken.None);
        var second = await issue.HandleIfNoneAsync(command, CancellationToken.None);

        Assert.NotNull(first);
        Assert.Null(second);
        Assert.Equal(BookingPersonalLink.Hash(first), booking.PersonalLinkHash);
    }

    [Fact]
    public async Task ASecondIssue_RetiresTheFirstToken()
    {
        var (repo, booking) = await ABookingAsync();
        var issue = new IssueBookingPersonalLinkHandler(repo);
        var first = await issue.HandleAsync(new IssueBookingPersonalLinkCommand(booking.TenantId, booking.Id), CancellationToken.None);
        var second = await issue.HandleAsync(new IssueBookingPersonalLinkCommand(booking.TenantId, booking.Id), CancellationToken.None);

        var get = new GetBookingByPersonalLinkHandler(repo);
        Assert.Null(await get.HandleAsync(new GetBookingByPersonalLinkQuery(first), CancellationToken.None));
        Assert.NotNull(await get.HandleAsync(new GetBookingByPersonalLinkQuery(second), CancellationToken.None));
    }

    [Fact]
    public async Task ABookingOfAnotherTenant_CannotHaveALinkIssued()
    {
        var (repo, booking) = await ABookingAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new IssueBookingPersonalLinkHandler(repo)
            .HandleAsync(new IssueBookingPersonalLinkCommand(TenantId.New(), booking.Id), CancellationToken.None));

        Assert.Equal("booking.not_found", ex.Message);
    }

    [Fact]
    public void TwoTokens_AreNeverEqual_AndAreUrlSafe()
    {
        var a = BookingPersonalLink.NewToken();
        var b = BookingPersonalLink.NewToken();

        Assert.NotEqual(a, b);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", a);
    }
}
