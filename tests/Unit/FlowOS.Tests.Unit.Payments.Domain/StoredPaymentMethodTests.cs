using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

public sealed class StoredPaymentMethodTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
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
        => Assert.Equal("payment.stored_method_token_required", Assert.Throws<InvalidOperationException>(() =>
            StoredPaymentMethod.Save(Tenant, Client, PaymentProvider.Monobank,
                new ProviderToken(""), "hash-1", new MaskedCardDisplay("Visa", "1902", null, null), Now)).Message);

    [Fact]
    public void Save_EmptyTokenHash_Throws()
        => Assert.Equal("payment.stored_method_token_hash_required", Assert.Throws<InvalidOperationException>(() =>
            StoredPaymentMethod.Save(Tenant, Client, PaymentProvider.Monobank,
                new ProviderToken("token-1"), "", new MaskedCardDisplay("Visa", "1902", null, null), Now)).Message);

    private static StoredPaymentMethod SaveWith(MaskedCardDisplay display) =>
        StoredPaymentMethod.Save(Tenant, Client, PaymentProvider.Monobank,
            new ProviderToken("token-1"), "hash-1", display, Now);

    [Theory]
    [InlineData("4111111111111111")]
    [InlineData("41111")]
    [InlineData("1")]
    public void Save_WithLast4OutsideTwoToFourCharacters_IsRefused(string last4)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SaveWith(new MaskedCardDisplay("Visa", last4, null, null)));

        Assert.Equal("payment_method.raw_card_data_forbidden", ex.Message);
    }

    [Theory]
    [InlineData("1902")]
    [InlineData("50")]
    [InlineData("")]
    public void Save_WithLast4TheCallbacksProduce_IsAccepted(string last4)
        => Assert.Equal(last4, SaveWith(new MaskedCardDisplay("Visa", last4, null, null)).Display.Last4);

    [Theory]
    [InlineData("Maestro")]
    [InlineData("visa")]
    [InlineData("4731 1850 0000 1902")]
    public void Save_WithABrandTheSystemDoesNotKnow_IsRefused(string brand)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SaveWith(new MaskedCardDisplay(brand, "1902", null, null)));

        Assert.Equal("payment_method.raw_card_data_forbidden", ex.Message);
    }

    [Theory]
    [InlineData("Visa")]
    [InlineData("Mastercard")]
    [InlineData("Unknown")]
    public void Save_WithAKnownBrand_IsAccepted(string brand)
        => Assert.Equal(brand, SaveWith(new MaskedCardDisplay(brand, "1902", null, null)).Display.Brand);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Save_WithoutBrand_IsRefused(string brand)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SaveWith(new MaskedCardDisplay(brand, "1902", null, null)));

        Assert.Equal("payment_method.raw_card_data_forbidden", ex.Message);
    }

    [Theory]
    [InlineData(0, 2030)]
    [InlineData(13, 2030)]
    [InlineData(12, 1999)]
    [InlineData(12, 2101)]
    [InlineData(12, 30)]
    public void Save_WithExpiryOutOfRange_IsRefused(int month, int year)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SaveWith(new MaskedCardDisplay("Visa", "1902", month, year)));

        Assert.Equal("payment_method.raw_card_data_forbidden", ex.Message);
    }

    [Fact]
    public void Save_WithExpiryInRange_IsAccepted()
        => Assert.Equal(2030, SaveWith(new MaskedCardDisplay("Visa", "1902", 12, 2030)).Display.ExpiryYear);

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

    // #2369 — GDPR ERASURE. Revoking a card stops it being CHARGED; it does not stop the ciphertext being
    // HELD. Those are different promises, and a person asking to be forgotten is asking for the second.
    [Fact]
    public void EraseToken_ClearsTheProviderToken_AndKeepsTheWholeAuditRecord()
    {
        var m = ActiveMethod(token: "tok-live", tokenHash: "hash-1");

        m.EraseToken(Now);

        // The one thing money can be taken with is gone…
        Assert.True(m.IsTokenErased);
        Assert.Empty(m.ProviderToken.Value);

        // …and everything DEC-067 keeps the row for is still there: what card it was, that we held it, and
        // when we stopped. The audit can still answer "did you hold this?" — it just cannot charge anyone.
        Assert.Equal("hash-1", m.TokenHash);
        Assert.Equal("1902", m.Display.Last4);
        Assert.Equal(Now, m.SavedAt);
        Assert.Equal(StoredPaymentMethodStatus.Revoked, m.Status);
        Assert.Equal(Now, m.RevokedAt);
        Assert.Single(m.DomainEvents.OfType<StoredPaymentMethodTokenErased>());
    }

    // An erased method may not remain chargeable-looking: a card with no token cannot be charged, and a
    // UI that showed it as Active would faithfully repeat a lie.
    [Fact]
    public void EraseToken_AlsoRevokes_SoNothingClaimsTheCardIsStillUsable()
    {
        var m = ActiveMethod();

        m.EraseToken(Now);

        Assert.Equal(StoredPaymentMethodStatus.Revoked, m.Status);
        Assert.Single(m.DomainEvents.OfType<StoredPaymentMethodRevoked>());
    }

    // Erasure is a state of the world, not an event you can run twice — and a GDPR fulfilment job that
    // retries must not append a second erasure to the audit trail as if it had found something to erase.
    [Fact]
    public void EraseToken_IsIdempotent_AndDoesNotRecordASecondErasure()
    {
        var m = ActiveMethod();
        m.EraseToken(Now);
        m.ClearDomainEvents();

        m.EraseToken(Now.AddMinutes(5));

        Assert.True(m.IsTokenErased);
        Assert.Empty(m.DomainEvents.OfType<StoredPaymentMethodTokenErased>());
    }

    // Revoking is NOT erasing, and the distinction is the entire defect this closes: before #2369 the
    // product had only this, and called it enough.
    [Fact]
    public void Revoke_DoesNotEraseTheToken_WhichIsWhyErasureHadToExist()
    {
        var m = ActiveMethod(token: "tok-live");

        m.Revoke(Now);

        Assert.False(m.IsTokenErased);
        Assert.Equal("tok-live", m.ProviderToken.Value);
    }
}
