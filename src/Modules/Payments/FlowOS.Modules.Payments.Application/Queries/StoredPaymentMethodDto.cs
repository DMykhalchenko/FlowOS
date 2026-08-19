// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

// No ProviderToken field — enforced by DTO reflection test (INV-PAY-006), not by convention alone.
public sealed record StoredPaymentMethodDto(
    Guid Id,
    Guid ClientId,
    string Provider,
    string Brand,
    string Last4,
    int? ExpiryMonth,
    int? ExpiryYear,
    string Status,
    DateTimeOffset SavedAt)
{
    public static StoredPaymentMethodDto From(StoredPaymentMethod m) => new(
        m.Id.Value,
        m.ClientId.Value,
        m.Provider.ToString(),
        m.Display.Brand,
        m.Display.Last4,
        m.Display.ExpiryMonth,
        m.Display.ExpiryYear,
        m.Status.ToString(),
        m.SavedAt);
}
