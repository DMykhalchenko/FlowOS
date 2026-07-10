using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

public sealed record StoredPaymentMethodSaved(
    TenantId TenantId,
    StoredPaymentMethodId StoredPaymentMethodId,
    PaymentClientId ClientId,
    PaymentProvider Provider,
    DateTimeOffset OccurredAt);
