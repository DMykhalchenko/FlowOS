namespace FlowOS.Modules.Payments.Domain.ValueObjects;

public readonly record struct PaymentProviderConnectionId(Guid Value)
{
    public static PaymentProviderConnectionId New() => new(Guid.NewGuid());
}
