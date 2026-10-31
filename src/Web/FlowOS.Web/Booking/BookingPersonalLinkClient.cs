// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Booking;

// #9046 layer 3 — the guest's personal link: a bearer token that proves a booking is theirs when they have no account.
public interface IBookingPersonalLinkClient
{
    // Mints (or replaces) the booking's token and returns it once; the booking keeps only a hash.
    Task<string> IssueAsync(Guid tenantId, Guid bookingId, CancellationToken cancellationToken);

    // The booking behind a token, or null for a token that names none.
    Task<PersonalLinkBooking?> FindAsync(string token, CancellationToken cancellationToken);

    // Cancels the booking the token names, through the same path a signed-in student's cancel takes.
    Task<CancelOutcome> CancelAsync(string token, string reasonCode, CancellationToken cancellationToken);
}

public sealed record PersonalLinkBooking(Guid BookingId, Guid SlotId, bool IsCancelled);

// ADR-0014: each call opens its own DI scope, so overlapping calls on one circuit never share a DbContext.
public sealed class BookingPersonalLinkClient : IBookingPersonalLinkClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public BookingPersonalLinkClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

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
        return view is null ? null : new PersonalLinkBooking(view.BookingId.Value, view.SlotId.Value, view.IsCancelled);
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
