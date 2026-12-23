// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

public sealed record IssueBookingPersonalLinkCommand(TenantId TenantId, BookingId BookingId);

// Returns the raw token; the aggregate keeps only its hash.
public sealed class IssueBookingPersonalLinkHandler
{
    private readonly IBookingRepository _repository;

    public IssueBookingPersonalLinkHandler(IBookingRepository repository) => _repository = repository;

    public async Task<string> HandleAsync(IssueBookingPersonalLinkCommand command, CancellationToken cancellationToken)
    {
        var booking = await _repository.FindAsync(command.BookingId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.not_found");

        var token = BookingPersonalLink.NewToken();
        booking.IssuePersonalLink(BookingPersonalLink.Hash(token));
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return token;
    }

    // #10533 — a link for a message, only when the booking has none: a second issue would replace the hash and kill a link the person already holds. Null when there is nothing to give.
    public async Task<string?> HandleIfNoneAsync(IssueBookingPersonalLinkCommand command, CancellationToken cancellationToken)
    {
        var booking = await _repository.FindAsync(command.BookingId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (booking is null || booking.PersonalLinkHash is not null || booking.Status == BookingStatus.Cancelled)
            return null;

        var token = BookingPersonalLink.NewToken();
        booking.IssuePersonalLink(BookingPersonalLink.Hash(token));
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return token;
    }
}
