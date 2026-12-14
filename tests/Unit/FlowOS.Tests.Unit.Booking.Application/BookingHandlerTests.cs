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
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)) { Author = BookingAuthor.Person },
            CancellationToken.None);

        Assert.Equal("Confirmed", dto.Status);
        Assert.NotEqual(Guid.Empty, dto.Id);
    }

    // #7673 (R1) — the Client route refuses a confidential class before anything is stored: such a class has no CRM client of the space to book for.
    [Fact]
    public async Task CreateBooking_ForAConfidentialClass_IsRefusedAndStoresNothing()
    {
        var repo = new FakeBookingRepository();
        var at = new DateTimeOffset(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new CreateBookingHandler(repo).HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: at, SlotIsConfidential: true) { Author = BookingAuthor.Person },
            CancellationToken.None));

        Assert.Equal("booking.confidential_class_has_no_client", ex.Message);
        Assert.Empty(await repo.GetByClientAsync(Tenant, Client, 0, 10, CancellationToken.None));
    }

    [Fact]
    public async Task CreateWalkInBooking_ForAConfidentialClass_IsRefused()
    {
        var repo = new FakeBookingRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new CreateWalkInBookingHandler(repo).HandleAsync(
            new CreateWalkInBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotIsConfidential: true),
            CancellationToken.None));

        Assert.Equal("booking.confidential_class_has_no_client", ex.Message);
    }

    // DEC-281 — a consent the caller resolved at its door is stored on the booking; a door that records none stores none.
    [Fact]
    public async Task CreateBooking_WithConsent_StoresItOnTheBooking()
    {
        var repo = new FakeBookingRepository();
        var at = new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero);

        var dto = await new CreateBookingHandler(repo).HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: at.AddYears(1),
                Consent: new ConsentRecord(2, 3, at, ConsentChannel.PublicPage))
            { Author = BookingAuthor.Person },
            CancellationToken.None);

        var stored = await repo.FindAsync(new BookingId(dto.Id), Tenant, CancellationToken.None);
        Assert.Equal(new ConsentRecord(2, 3, at, ConsentChannel.PublicPage), stored!.Consent);
    }

    [Fact]
    public async Task CreateBooking_EligibleMembership_CreatesBooking()
    {
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo, new FakeMembershipValidationPort(eligible: true));

        var dto = await handler.HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1), MembershipId: Guid.NewGuid()) { Author = BookingAuthor.Person },
            CancellationToken.None);

        Assert.Equal("Confirmed", dto.Status);
    }

    // #3106 — the assertion the neighbouring test above CANNOT make.
    //
    // `CreateBooking_EligibleMembership_CreatesBooking` passes a membership id and asserts only the status,
    // so it passes whether the booking records the membership or throws it away — which is exactly what the
    // code did until now (#3096 handed the id to the gate and dropped it). This asserts the FACT survives.
    [Fact]
    public async Task CreateBooking_WithAMembership_RecordsWhichOneAdmittedThem()
    {
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo, new FakeMembershipValidationPort(eligible: true));
        var membership = Guid.NewGuid();

        var dto = await handler.HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1), MembershipId: membership) { Author = BookingAuthor.Person },
            CancellationToken.None);

        var stored = await repo.FindAsync(new BookingId(dto.Id), Tenant, CancellationToken.None);
        Assert.Equal(membership, stored!.MembershipId);
    }

    // The pair that keeps null meaningful. Without it, "this person paid per class" and "we failed to
    // record the membership" are the same row — and that ambiguity is precisely how an unused MembershipId
    // sat unnoticed long enough to become #3093. In a column it would be unfixable after the fact.
    [Fact]
    public async Task CreateBooking_WithoutAMembership_RecordsNullMeaningPayPerClass()
    {
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo);

        var dto = await handler.HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)) { Author = BookingAuthor.Person },
            CancellationToken.None);

        var stored = await repo.FindAsync(new BookingId(dto.Id), Tenant, CancellationToken.None);
        Assert.Null(stored!.MembershipId);
    }

    [Fact]
    public async Task CreateBooking_ExhaustedMembership_ThrowsBeforeBooking()
    {
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo, new FakeMembershipValidationPort(eligible: false));

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1), MembershipId: Guid.NewGuid()) { Author = BookingAuthor.Person },
            CancellationToken.None));

        Assert.Equal(0, await repo.CountByClientAsync(Tenant, Client, CancellationToken.None));
    }

    private sealed class FakeMembershipValidationPort : IMembershipValidationPort
    {
        private readonly bool _eligible;
        public FakeMembershipValidationPort(bool eligible) => _eligible = eligible;

        public Task<bool> ValidateForBookingAsync(TenantId tenantId, Guid? membershipId, Guid slotId, CancellationToken ct)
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
                new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: true, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)) { Author = BookingAuthor.Person },
                CancellationToken.None));
    }

    [Fact]
    public async Task CreateBooking_SlotFull_Throws()
    {
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 0, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)) { Author = BookingAuthor.Person },
                CancellationToken.None));
    }

    [Fact]
    public async Task CreateBooking_DuplicateActiveBooking_Throws()
    {
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo);

        await handler.HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)) { Author = BookingAuthor.Person },
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)) { Author = BookingAuthor.Person },
                CancellationToken.None));
    }

    // #6212 — the unauthenticated-visitor caller shape (#6211): a ClientId minted moments earlier for a
    // still-unlinked CRM Client (#6213), reporting an OTP-verified phone in place of a signed-in
    // FlowOSUser's confirmed email. CreateBookingCommand carries no actor identity today and needs none —
    // this asserts the full handler (repository, capacity count, duplicate check included) accepts that
    // shape exactly like any authenticated caller's.
    [Fact]
    public async Task CreateBooking_ForAFreshlyMintedUnlinkedClient_WithVerifiedPhone_ReturnsConfirmedDto()
    {
        var repo = new FakeBookingRepository();
        var handler = new CreateBookingHandler(repo);
        var freshlyMintedClientId = ClientId.New();

        var dto = await handler.HandleAsync(
            new CreateBookingCommand(Tenant, freshlyMintedClientId, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)) { Author = BookingAuthor.Person },
            CancellationToken.None);

        Assert.Equal("Confirmed", dto.Status);
    }

    // ── CancelBookingHandler ──────────────────────────────────────────────

    [Fact]
    public async Task CancelBooking_WithinWindow_Succeeds()
    {
        var repo = new FakeBookingRepository();
        var created = await new CreateBookingHandler(repo).HandleAsync(
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)) { Author = BookingAuthor.Person },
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
            new CreateBookingCommand(Tenant, Client, Slot, SlotCapacity: 10, TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true, SlotStartUtc: DateTimeOffset.UtcNow.AddHours(1)) { Author = BookingAuthor.Person },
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

        await createHandler.HandleAsync(new CreateBookingCommand(Tenant, Client, Slot, 10, false, false, DateTimeOffset.UtcNow.AddHours(1), true) { Author = BookingAuthor.Person }, CancellationToken.None);
        await createHandler.HandleAsync(new CreateBookingCommand(Tenant, Client, SlotId.New(), 10, false, false, DateTimeOffset.UtcNow.AddHours(1), true) { Author = BookingAuthor.Person }, CancellationToken.None);
        await createHandler.HandleAsync(new CreateBookingCommand(Tenant, otherClient, SlotId.New(), 10, false, false, DateTimeOffset.UtcNow.AddHours(1), true) { Author = BookingAuthor.Person }, CancellationToken.None);
        await createHandler.HandleAsync(new CreateBookingCommand(otherTenant, Client, SlotId.New(), 10, false, false, DateTimeOffset.UtcNow.AddHours(1), true) { Author = BookingAuthor.Person }, CancellationToken.None);

        var result = await new GetClientBookingsQueryHandler(repo).HandleAsync(
            new GetClientBookingsQuery(Tenant, Client, FlowOS.BuildingBlocks.Application.Pagination.PageRequest.Of(1, 100)), CancellationToken.None);

        Assert.Equal(2, result.Items.Count);
    }
}
