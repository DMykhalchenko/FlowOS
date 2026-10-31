// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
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
}
