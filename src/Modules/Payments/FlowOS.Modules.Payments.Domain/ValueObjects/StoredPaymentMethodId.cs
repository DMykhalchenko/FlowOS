namespace FlowOS.Modules.Payments.Domain.ValueObjects;

public readonly record struct StoredPaymentMethodId(Guid Value)
{
    public static StoredPaymentMethodId New() => new(Guid.NewGuid());
}
