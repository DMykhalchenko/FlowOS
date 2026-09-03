// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Security;

public sealed class RefundProviderRegistry : IRefundProviderRegistry
{
    private readonly Dictionary<PaymentProvider, IRefundProvider> _byRail;

    public RefundProviderRegistry(IEnumerable<IRefundProvider> providers)
    {
        _byRail = [];
        foreach (var provider in providers)
        {
            // Two implementations claiming one rail is a composition mistake with no safe resolution —
            // picking either would send real money through a provider nobody chose, and the only symptom
            // would be refunds landing in the wrong merchant account. So it refuses, the same answer
            // platform billing's acquirer selection gives an unrecognised name (ADR-0020 rule 2).
            //
            // WHEN it refuses, precisely: this type is resolved per scope, so the throw lands on the
            // first resolution rather than at process start. That is not a gap — ProductionServiceGraphTests
            // constructs every registration in a scope, so a duplicate is a red build, which is earlier
            // than a startup crash would be. The error is a registered, localized code because on the
            // path where it DOES reach a user it goes through the same host-facing catch as every other
            // payment error, and an unlocalized key on screen is #4671 all over again.
            if (!_byRail.TryAdd(provider.Provider, provider))
                throw new InvalidOperationException(DomainErrorCodes.Payment.RefundProviderDuplicate);
        }
    }

    public IRefundProvider? For(PaymentProvider? provider)
        => provider is { } rail && _byRail.TryGetValue(rail, out var found) ? found : null;
}
