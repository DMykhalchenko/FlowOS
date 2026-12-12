// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Web.Booking;

// #9046 layer 3 — the guest's personal link: a bearer token that proves a booking is theirs when they have no account.
public interface IBookingPersonalLinkClient
{
    // Mints (or replaces) the booking's token and returns it once; the booking keeps only a hash.
    Task<string> IssueAsync(Guid tenantId, Guid bookingId, CancellationToken cancellationToken);

    // The booking behind a token, or null for a token that names none.
    Task<PersonalLinkBooking?> FindAsync(string token, CancellationToken cancellationToken);

    // #9373 — a one-time key for the way back from the payment provider's checkout: valid once, for minutes, and it only leads the guest to
    // their own link. The provider is given this, never the token.
    Task<string> IssueReturnKeyAsync(string token, CancellationToken cancellationToken);

    // Spends a return key; the token of the booking it belongs to, or null for a key that is spent, expired or unknown.
    Task<string?> ExchangeReturnKeyAsync(string key, CancellationToken cancellationToken);

    // Cancels the booking the token names, through the same path a signed-in student's cancel takes.
    Task<CancelOutcome> CancelAsync(string token, string reasonCode, CancellationToken cancellationToken);
}

// ReturnedFromProvider: the server's own record that the guest just came back with a spent return key (#9373).
public sealed record PersonalLinkBooking(Guid BookingId, Guid SlotId, bool IsCancelled, bool ReturnedFromProvider = false);

// ADR-0014: each call opens its own DI scope, so overlapping calls on one circuit never share a DbContext.
public sealed class BookingPersonalLinkClient : IBookingPersonalLinkClient
{
    internal const string SealPurpose = "FlowOS.Booking.PersonalLink.ReturnKey.v1";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDataProtector _sealer;

    public BookingPersonalLinkClient(IServiceScopeFactory scopeFactory, IDataProtectionProvider dataProtection)
    {
        _scopeFactory = scopeFactory;
        _sealer = dataProtection.CreateProtector(SealPurpose);
    }

    public async Task<string> IssueReturnKeyAsync(string token, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IssueBookingReturnKeyHandler>()
            .HandleAsync(new IssueBookingReturnKeyCommand(token, _sealer.Protect(token)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> ExchangeReturnKeyAsync(string key, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sealedToken = await scope.ServiceProvider.GetRequiredService<ExchangeBookingReturnKeyHandler>()
            .HandleAsync(new ExchangeBookingReturnKeyCommand(key), cancellationToken).ConfigureAwait(false);
        if (sealedToken is null)
            return null;

        try
        {
            return _sealer.Unprotect(sealedToken);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            // Sealed under a key ring this host no longer has (a restart that lost its keys): the key is spent either way.
            return null;
        }
    }

    public async Task<string> IssueAsync(Guid tenantId, Guid bookingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IssueBookingPersonalLinkHandler>()
            .HandleAsync(new IssueBookingPersonalLinkCommand(new TenantId(tenantId), new BookingId(bookingId)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<PersonalLinkBooking?> FindAsync(string token, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var view = await scope.ServiceProvider.GetRequiredService<GetBookingByPersonalLinkHandler>()
            .HandleAsync(new GetBookingByPersonalLinkQuery(token), cancellationToken).ConfigureAwait(false);
        return view is null ? null : new PersonalLinkBooking(view.BookingId.Value, view.SlotId.Value, view.IsCancelled, view.ReturnedFromProvider);
    }

    public async Task<CancelOutcome> CancelAsync(string token, string reasonCode, CancellationToken cancellationToken)
    {
        var booking = await FindAsync(token, cancellationToken).ConfigureAwait(false);
        if (booking is null || booking.IsCancelled)
            return CancelOutcome.Failed;

        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IEventDetailClient>()
            .CancelAsync(booking.SlotId, booking.BookingId, reasonCode, cancellationToken).ConfigureAwait(false);
    }
}
