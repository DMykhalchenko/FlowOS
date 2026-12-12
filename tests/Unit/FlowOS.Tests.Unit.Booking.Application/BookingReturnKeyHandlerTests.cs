// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingStatus = FlowOS.Modules.Booking.Domain.Entities.BookingStatus;

namespace FlowOS.Tests.Unit.Booking.Application;

// #9373 — the payment provider gets a one-time return key, never the personal token.
public sealed class BookingReturnKeyHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 12, 9, 0, 0, TimeSpan.Zero);
    private const string Sealed = "sealed-token";

    private readonly FakeTimeProvider _clock = new(Now);

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
    private readonly FakeBookingRepository _repo = new();

    private async Task<(BookingAggregate Booking, string Token, string Key)> AKeyedBookingAsync()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, Now);
        await _repo.AddAsync(booking, CancellationToken.None);
        var token = await new IssueBookingPersonalLinkHandler(_repo)
            .HandleAsync(new IssueBookingPersonalLinkCommand(booking.TenantId, booking.Id), CancellationToken.None);
        var key = await new IssueBookingReturnKeyHandler(_repo, _clock)
            .HandleAsync(new IssueBookingReturnKeyCommand(token, Sealed), CancellationToken.None);
        return (booking, token, key);
    }

    private Task<string?> ExchangeAsync(string key)
        => new ExchangeBookingReturnKeyHandler(_repo, _clock).HandleAsync(new ExchangeBookingReturnKeyCommand(key), CancellationToken.None);

    [Fact]
    public async Task TheKey_IsNotTheToken_AndTheBookingKeepsOnlyItsHash()
    {
        var (booking, token, key) = await AKeyedBookingAsync();

        Assert.NotEqual(token, key);
        Assert.NotEqual(key, booking.ReturnKeyHash);
        Assert.Equal(BookingPersonalLink.Hash(key), booking.ReturnKeyHash);
    }

    // DEC-297 / #10532 — the sealed copy of the token that the SMS of a PAID booking is sent from. It outlives the return key (the guest may come back
    // from the provider before the payment settles), it goes when the personal link is revoked, and it is erased on demand, repeatedly.
    [Fact]
    public async Task TheSealedToken_IsKeptForThePaidLinkSms_AndTheReturnDoesNotSpendIt()
    {
        var (booking, _, key) = await AKeyedBookingAsync();

        Assert.Equal(Sealed, booking.PaidLinkSealedToken);
        await ExchangeAsync(key);

        Assert.Null(booking.ReturnKeySealedToken);
        Assert.Equal(Sealed, booking.PaidLinkSealedToken);
    }

    [Fact]
    public async Task TheSealedToken_GoesWhenThePersonalLinkIsRevoked_AndWhenForgotten_Twice()
    {
        var (revoked, _, _) = await AKeyedBookingAsync();
        revoked.RevokePersonalLink();
        Assert.Null(revoked.PaidLinkSealedToken);

        var (forgotten, _, _) = await AKeyedBookingAsync();
        forgotten.ForgetPaidLinkToken();
        forgotten.ForgetPaidLinkToken();
        Assert.Null(forgotten.PaidLinkSealedToken);
    }

    [Fact]
    public async Task AnEmptySealedToken_IsNotKept()
    {
        var (booking, _, _) = await AKeyedBookingAsync();

        var ex = Assert.Throws<InvalidOperationException>(() => booking.KeepPaidLinkToken(string.Empty));

        Assert.Equal("booking.return_key_token_invalid", ex.Message);
        Assert.Equal(Sealed, booking.PaidLinkSealedToken);
    }

    [Fact]
    public async Task TheKey_WorksOnce_AndYieldsTheSealedToken()
    {
        var (_, _, key) = await AKeyedBookingAsync();

        Assert.Equal(Sealed, await ExchangeAsync(key));
        Assert.Null(await ExchangeAsync(key));
    }

    [Fact]
    public async Task TheKey_OpensNothingElse_TheBookingStaysConfirmedAndTheTokenStaysValid()
    {
        var (booking, token, key) = await AKeyedBookingAsync();

        await ExchangeAsync(key);

        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        var view = await new GetBookingByPersonalLinkHandler(_repo, _clock)
            .HandleAsync(new GetBookingByPersonalLinkQuery(token), CancellationToken.None);
        Assert.NotNull(view);
        Assert.False(view.IsCancelled);
    }

    [Fact]
    public async Task AfterItsLifetime_TheKeyYieldsNothing_AndIsSpent()
    {
        var (booking, _, key) = await AKeyedBookingAsync();

        _clock.Advance(BookingPersonalLink.ReturnKeyLifetime + TimeSpan.FromSeconds(1));

        Assert.Null(await ExchangeAsync(key));
        Assert.Null(booking.ReturnKeyHash);
        Assert.Null(booking.ReturnedAtUtc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-key")]
    public async Task AnyOtherText_YieldsNothing(string text)
    {
        await AKeyedBookingAsync();

        Assert.Null(await ExchangeAsync(text));
    }

    [Fact]
    public async Task ANewKey_ReplacesTheOldOne()
    {
        var (_, token, first) = await AKeyedBookingAsync();

        var second = await new IssueBookingReturnKeyHandler(_repo, _clock)
            .HandleAsync(new IssueBookingReturnKeyCommand(token, Sealed), CancellationToken.None);

        Assert.Null(await ExchangeAsync(first));
        Assert.Equal(Sealed, await ExchangeAsync(second));
    }

    [Fact]
    public async Task TheReturn_IsServerDerived_FromTheSpentKey_AndOnlyForAWhile()
    {
        var (_, token, key) = await AKeyedBookingAsync();
        var read = new GetBookingByPersonalLinkHandler(_repo, _clock);
        Assert.False((await read.HandleAsync(new GetBookingByPersonalLinkQuery(token), CancellationToken.None))!.ReturnedFromProvider);

        await ExchangeAsync(key);

        Assert.True((await read.HandleAsync(new GetBookingByPersonalLinkQuery(token), CancellationToken.None))!.ReturnedFromProvider);
        _clock.Advance(BookingPersonalLink.ReturnedWindow + TimeSpan.FromSeconds(1));
        Assert.False((await read.HandleAsync(new GetBookingByPersonalLinkQuery(token), CancellationToken.None))!.ReturnedFromProvider);
    }

    [Fact]
    public async Task ANewCheckout_ClearsThePreviousReturn()
    {
        var (booking, token, key) = await AKeyedBookingAsync();
        await ExchangeAsync(key);

        await new IssueBookingReturnKeyHandler(_repo, _clock)
            .HandleAsync(new IssueBookingReturnKeyCommand(token, Sealed), CancellationToken.None);

        Assert.Null(booking.ReturnedAtUtc);
    }

    [Fact]
    public async Task AnExpiredKey_DoesNotMarkTheGuestAsReturned()
    {
        var (_, token, key) = await AKeyedBookingAsync();
        _clock.Advance(BookingPersonalLink.ReturnKeyLifetime + TimeSpan.FromSeconds(1));

        await ExchangeAsync(key);

        var view = await new GetBookingByPersonalLinkHandler(_repo, _clock)
            .HandleAsync(new GetBookingByPersonalLinkQuery(token), CancellationToken.None);
        Assert.False(view!.ReturnedFromProvider);
    }

    [Fact]
    public async Task AKeyForABookingWithNoPersonalLink_IsRefused()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now);
        await _repo.AddAsync(booking, CancellationToken.None);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            booking.IssueReturnKey(BookingPersonalLink.Hash("k"), Sealed, Now, BookingPersonalLink.ReturnKeyLifetime));
        Assert.Equal("booking.return_key_requires_personal_link", ex.Message);
    }
}
