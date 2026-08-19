// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #2369 — the Payments half of a GDPR erasure (DEC-067).
//
// Erasing a client used to erase a CLIENT: their name, email, phone and platform link, in CRM. Their
// stored card token — the encrypted string money can be taken with — stayed exactly where it was, in
// Payments, because nothing crossed the boundary. And the erasure-status endpoint answered `isErased:
// true` the whole time. The system said "forgotten" and held the card.
//
// This erases the tokens and nothing else. The rows survive with their hash, their mask, their timestamps
// and their Saved/Revoked/Erased trail — DEC-067 forbids the hard delete precisely so a studio can still
// answer "did we hold this, and when did we stop?". It can. What it can no longer do is charge anyone.
public sealed record EraseStoredPaymentTokensCommand(TenantId TenantId, PaymentClientId ClientId);

public sealed class EraseStoredPaymentTokensHandler
{
    private readonly IStoredPaymentMethodRepository _repository;

    public EraseStoredPaymentTokensHandler(IStoredPaymentMethodRepository repository) => _repository = repository;

    // Returns how many methods held a token before this ran — the number the audit record wants, and the
    // number an erasure receipt should be able to state.
    public async Task<int> HandleAsync(EraseStoredPaymentTokensCommand command, CancellationToken cancellationToken)
    {
        var methods = await _repository
            .GetByClientAsync(command.TenantId, command.ClientId, cancellationToken)
            .ConfigureAwait(false);

        var erased = 0;
        foreach (var method in methods)
        {
            if (method.IsTokenErased)
                continue;

            method.EraseToken(DateTimeOffset.UtcNow);
            erased++;
        }

        if (erased > 0)
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return erased;
    }
}
