// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;

namespace FlowOS.Modules.Payments.Application.Commands;

// #3832 / owner ruling on #3845 — the grace half of a refusal.
//
// A declined card ends the ATTEMPT, not necessarily the intent: the client is at the checkout and usually
// reaches for another card. So the refusal starts a clock, and this sweep is the clock running out. It is
// the sibling of ExpireStalePaymentsCommand — that one resolves a checkout nobody ever came back to, this
// one resolves a checkout that came back refused and was then left alone.
//
// `Grace` is passed in for the same reason ExpireStalePaymentsCommand's `Ttl` is: the domain has no opinion
// on how long a client should get to find a second card, and the caller is the one that is configured.
public sealed record LapseFailedPaymentsCommand(DateTimeOffset Now, TimeSpan Grace, int BatchSize = 200);

public sealed class LapseFailedPaymentsHandler
{
    private readonly IPaymentRepository _payments;

    public LapseFailedPaymentsHandler(IPaymentRepository payments) => _payments = payments;

    public async Task<int> HandleAsync(LapseFailedPaymentsCommand command, CancellationToken cancellationToken)
    {
        var lapsed = await _payments
            .GetLapsedFailuresAsync(command.Now - command.Grace, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (lapsed.Count == 0)
            return 0;

        foreach (var payment in lapsed)
            payment.LapseAfterFailure(command.Now);

        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return lapsed.Count;
    }
}
