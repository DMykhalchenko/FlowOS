using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

public sealed class BookingHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly ClientId Client = ClientId.New();
    private static readonly SlotId Slot = SlotId.New();

    // ── CreateBookingHandler ──────────────────────────────────────────────

    [Fact]
    public async Task CreateBooking_ValidInput_ReturnsConfirmedDto()
    {
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo);

        var dto = await handler.HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)),
            CancellationToken.None);

        Assert.Equal("Confirmed", dto.Status);
        Assert.NotEqual(Guid.Empty, dto.Id);
    }

    [Fact]
    public async Task CreateBooking_EligibleMembership_CreatesBooking()
    {
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo, new FakeMembershipValidationPort(eligible: true));

        var dto = await handler.HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1), MembershipId: Guid.NewGuid()),
            CancellationToken.None);

        Assert.Equal("Confirmed", dto.Status);
    }

    [Fact]
    public async Task CreateBooking_ExhaustedMembership_ThrowsBeforeBooking()
    {
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo, new FakeMembershipValidationPort(eligible: false));

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1), MembershipId: Guid.NewGuid()),
            CancellationToken.None));

        Assert.Equal(0, await repo.CountByClientAsync(Tenant, Client, CancellationToken.None));
    }

    private sealed class FakeMembershipValidationPort : IMembershipValidationPort
    {
        private readonly bool _eligible;
        public FakeMembershipValidationPort(bool eligible) => _eligible = eligible;

        public Task<bool> ValidateForBookingAsync(TenantId tenantId, Guid? membershipId, CancellationToken ct)
            => _eligible
                ? Task.FromResult(true)
                : throw new InvalidOperationException("membership.no_visits_remaining");

        public Task<bool> IsEligibleForPromotionAsync(TenantId tenantId, Guid clientId, CancellationToken ct)
            => Task.FromResult(_eligible);
    }

    [Fact]
    public async Task CreateBooking_TenantSuspended_Throws()
    {
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: true, BookerIsSlotInstructor: false, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)),
                CancellationToken.None));
    }

    [Fact]
    public async Task CreateBooking_SlotFull_Throws()
    {
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 0, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)),
                CancellationToken.None));
    }

    [Fact]
    public async Task CreateBooking_DuplicateActiveBooking_Throws()
    {
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo);

        await handler.HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)),
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)),
                CancellationToken.None));
    }

    // ── CancelBookingHandler ──────────────────────────────────────────────

    [Fact]
    public async Task CancelBooking_WithinWindow_Succeeds()
    {
        var repo = new FakeBookingRepository();
        var created = await new CreateBookingHandler(repo).HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)),
            CancellationToken.None);

        var classStart = DateTimeOffset.UtcNow.AddHours(2);
        var dto = await new CancelBookingHandler(repo).HandleAsync(
            new CancelBookingCommand(Tenant, new BookingId(created.Id), classStart, TimeSpan.FromHours(1), "client_request"),
            CancellationToken.None);

        Assert.Equal("Cancelled", dto.Status);
        Assert.Equal("client_request", dto.CancellationReasonCode);
    }

    [Fact]
    public async Task CancelBooking_PastWindow_Throws()
    {
        var repo = new FakeBookingRepository();
        var created = await new CreateBookingHandler(repo).HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)),
            CancellationToken.None);

        var classStart = DateTimeOffset.UtcNow.AddMinutes(-1);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CancelBookingHandler(repo).HandleAsync(
                new CancelBookingCommand(Tenant, new BookingId(created.Id), classStart, TimeSpan.FromHours(1), "client_request"),
                CancellationToken.None));
    }

    [Fact]
    public async Task CancelBooking_NotFound_Throws()
    {
        var repo = new FakeBookingRepository();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CancelBookingHandler(repo).HandleAsync(
                new CancelBookingCommand(Tenant, BookingId.New(), DateTimeOffset.UtcNow.AddHours(2), TimeSpan.FromHours(1), "x"),
                CancellationToken.None));
    }

    // ── GetClientBookingsQueryHandler ─────────────────────────────────────

    [Fact]
    public async Task GetClientBookings_ReturnsTenantAndClientScoped()
    {
        var otherClient = ClientId.New();
        var otherTenant = TenantId.New();
        var repo = new FakeBookingRepository();
        var createHandler = new CreateBookingHandler(repo);

        await createHandler.HandleAsync(new CreateBookingCommand(Tenant, Client, Slot, 10, false, false, DateTimeOffset.UtcNow.AddHours(1)), CancellationToken.None);
        await createHandler.HandleAsync(new CreateBookingCommand(Tenant, Client, SlotId.New(), 10, false, false, DateTimeOffset.UtcNow.AddHours(1)), CancellationToken.None);
        await createHandler.HandleAsync(new CreateBookingCommand(Tenant, otherClient, SlotId.New(), 10, false, false, DateTimeOffset.UtcNow.AddHours(1)), CancellationToken.None);
        await createHandler.HandleAsync(new CreateBookingCommand(otherTenant, Client, SlotId.New(), 10, false, false, DateTimeOffset.UtcNow.AddHours(1)), CancellationToken.None);

        var result = await new GetClientBookingsQueryHandler(repo).HandleAsync(
            new GetClientBookingsQuery(Tenant, Client, FlowOS.BuildingBlocks.Application.Pagination.PageRequest.Of(1, 100)), CancellationToken.None);

        Assert.Equal(2, result.Items.Count);
    }
}
