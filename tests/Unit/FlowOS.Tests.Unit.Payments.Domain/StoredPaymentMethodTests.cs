using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

public sealed class StoredPaymentMethodTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static StoredPaymentMethod ActiveMethod(string token = "token-1", string tokenHash = "hash-1") =>
        StoredPaymentMethod.Save(
            Tenant, Client, PaymentProvider.Monobank,
            new ProviderToken(token), tokenHash, new MaskedCardDisplay("Visa", "1902", null, null), Now);

    [Fact]
    public void Save_ValidInput_IsActive_EmitsStoredPaymentMethodSaved()
    {
        var m = ActiveMethod();

        Assert.Equal(StoredPaymentMethodStatus.Active, m.Status);
        Assert.Equal(Now, m.SavedAt);
        Assert.Null(m.RevokedAt);
        Assert.Single(m.DomainEvents.OfType<StoredPaymentMethodSaved>());
    }

    [Fact]
    public void Save_EmptyToken_Throws()
        => Assert.Throws<InvalidOperationException>(() =>
            StoredPaymentMethod.Save(Tenant, Client, PaymentProvider.Monobank,
                new ProviderToken(""), "hash-1", new MaskedCardDisplay("Visa", "1902", null, null), Now));

    [Fact]
    public void Save_EmptyTokenHash_Throws()
        => Assert.Throws<InvalidOperationException>(() =>
            StoredPaymentMethod.Save(Tenant, Client, PaymentProvider.Monobank,
                new ProviderToken("token-1"), "", new MaskedCardDisplay("Visa", "1902", null, null), Now));

    [Fact]
    public void Display_ExpiryFields_AreNullable_NeitherProviderSuppliesExpiry()
    {
        // #2296 — Monobank's walletData and LiqPay's subscribe callback both omit expiry in FlowOS's
        // hosted-page-only flow; MaskedCardDisplay must accept null rather than force a fabricated value.
        var m = ActiveMethod();

        Assert.Null(m.Display.ExpiryMonth);
        Assert.Null(m.Display.ExpiryYear);
    }

    [Fact]
    public void Revoke_FromActive_TransitionsToRevoked_EmitsStoredPaymentMethodRevoked()
    {
        var m = ActiveMethod();
        m.Revoke(Now.AddMinutes(1));

        Assert.Equal(StoredPaymentMethodStatus.Revoked, m.Status);
        Assert.Equal(Now.AddMinutes(1), m.RevokedAt);
        Assert.Single(m.DomainEvents.OfType<StoredPaymentMethodRevoked>());
    }

    [Fact]
    public void Revoke_AlreadyRevoked_IsIdempotent_NoDuplicateEvent()
    {
        var m = ActiveMethod();
        m.Revoke(Now.AddMinutes(1));
        m.Revoke(Now.AddMinutes(2));

        Assert.Equal(StoredPaymentMethodStatus.Revoked, m.Status);
        Assert.Equal(Now.AddMinutes(1), m.RevokedAt); // unchanged by the second call
        Assert.Single(m.DomainEvents.OfType<StoredPaymentMethodRevoked>());
    }
}
