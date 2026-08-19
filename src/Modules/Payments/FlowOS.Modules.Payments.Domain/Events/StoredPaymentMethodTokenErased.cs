// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #2369 — the provider token was erased under a GDPR request. Distinct from `StoredPaymentMethodRevoked`,
// and the distinction is the point: REVOKED says "we will not charge this card"; ERASED says "we no longer
// hold the means to". A person asking to be forgotten is asking for the second, and until now they only
// ever got the first.
//
// The event carries no token, obviously — but it is also deliberately the record that the erasure HAPPENED,
// which is what DEC-067's audit trail is for: the row survives so the studio can answer "did we hold this,
// and when did we stop?" It can. What it can no longer do is take money.
public sealed record StoredPaymentMethodTokenErased(
    TenantId TenantId,
    StoredPaymentMethodId StoredPaymentMethodId,
    PaymentClientId ClientId,
    PaymentProvider Provider,
    DateTimeOffset OccurredAt);
