// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;

namespace FlowOS.Modules.Booking.Application.Commands;

// SealedToken is the personal link token as the host sealed it: Booking keeps only the token's hash, so the exchange cannot recompute it.
public sealed record IssueBookingReturnKeyCommand(string Token, string SealedToken);

// #9373 — what the payment provider gets instead of the personal token. Returns the raw key; the aggregate keeps its hash.
public sealed class IssueBookingReturnKeyHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public IssueBookingReturnKeyHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<string> HandleAsync(IssueBookingReturnKeyCommand command, CancellationToken cancellationToken)
    {
        var booking = await _repository.FindByPersonalLinkHashAsync(BookingPersonalLink.Hash(command.Token), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.not_found");

        var key = BookingPersonalLink.NewReturnKey();
        booking.IssueReturnKey(BookingPersonalLink.Hash(key), command.SealedToken, _clock.GetUtcNow(), BookingPersonalLink.ReturnKeyLifetime);
        booking.KeepPaidLinkToken(command.SealedToken);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return key;
    }
}
