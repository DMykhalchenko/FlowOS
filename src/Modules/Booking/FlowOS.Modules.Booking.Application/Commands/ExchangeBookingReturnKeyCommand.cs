// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;

namespace FlowOS.Modules.Booking.Application.Commands;

public sealed record ExchangeBookingReturnKeyCommand(string Key);

// #9373 — spends a return key. The only thing it yields is the sealed token of the guest's own booking, once, while the key lives;
// it cancels nothing, opens no payment and reads nothing else. A spent, expired or unknown key yields null.
public sealed class ExchangeBookingReturnKeyHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public ExchangeBookingReturnKeyHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<string?> HandleAsync(ExchangeBookingReturnKeyCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Key))
            return null;

        return await _repository.ConsumeReturnKeyAsync(BookingPersonalLink.Hash(command.Key), _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
    }
}
