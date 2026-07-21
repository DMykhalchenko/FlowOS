using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #3180b — the platform-billing card-on-file. A SEPARATE aggregate from the client→studio Payments
// module's StoredPaymentMethod: its own opaque token, never joined, subject-keyed like Subscription.
public sealed class BillingPaymentMethodTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 21, 12, 0, 0, TimeSpan.Zero);
    private static SubscriptionSubject AStudio() => SubscriptionSubject.Studio(TenantId.New());

    private static BillingPaymentMethod Saved() => BillingPaymentMethod.Save(
        AStudio(), BillingProvider.LiqPay, new RecurringToken("tok_ciphertext"), "hash-abc",
        new CardDisplay("Visa", "4242"), Now);

    [Fact]
    public void Save_StoresAnActiveMethod_WithSafeDisplay_AndRaisesAnEventCarryingNoToken()
    {
        var subject = AStudio();

        var method = BillingPaymentMethod.Save(
            subject, BillingProvider.LiqPay, new RecurringToken("tok_ciphertext"), "hash-abc",
            new CardDisplay("Visa", "4242"), Now);

        Assert.Equal(BillingPaymentMethodStatus.Active, method.Status);
        Assert.Equal("Visa", method.Display.Brand);
        Assert.Equal("4242", method.Display.Last4);
        var saved = Assert.IsType<BillingMethodSaved>(Assert.Single(method.DomainEvents));
        Assert.Equal(subject, saved.Subject);
        // The token must never leave the aggregate — the event has no field that could carry it.
        Assert.DoesNotContain("tok_ciphertext", saved.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void RecurringToken_IsRedacted_SoAnAccidentalLogCannotLeakIt()
    {
        Assert.Equal("[REDACTED]", new RecurringToken("tok_secret").ToString());
        Assert.DoesNotContain("tok_secret", $"{new RecurringToken("tok_secret")}", StringComparison.Ordinal);
    }

    [Fact]
    public void Save_WithNoToken_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => BillingPaymentMethod.Save(
            AStudio(), BillingProvider.LiqPay, new RecurringToken(""), "hash", new CardDisplay("Visa", "4242"), Now));
        Assert.Equal("platform.billing.method_token_required", ex.Message);
    }

    [Fact]
    public void Save_WithNoTokenHash_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => BillingPaymentMethod.Save(
            AStudio(), BillingProvider.LiqPay, new RecurringToken("tok"), "  ", new CardDisplay("Visa", "4242"), Now));
        Assert.Equal("platform.billing.method_token_hash_required", ex.Message);
    }

    [Fact]
    public void Revoke_MarksRevoked_PreservesTheRow_AndRaisesAnEvent()
    {
        var method = Saved();
        method.ClearDomainEvents();

        method.Revoke(Now + TimeSpan.FromDays(1));

        Assert.Equal(BillingPaymentMethodStatus.Revoked, method.Status);
        Assert.Equal(Now + TimeSpan.FromDays(1), method.RevokedAt);
        Assert.IsType<BillingMethodRevoked>(Assert.Single(method.DomainEvents));
    }

    [Fact]
    public void Revoke_IsIdempotent_ARepeatIsASafeNoOp()
    {
        var method = Saved();
        method.Revoke(Now);
        method.ClearDomainEvents();

        method.Revoke(Now + TimeSpan.FromDays(1)); // repeat

        Assert.Equal(BillingPaymentMethodStatus.Revoked, method.Status);
        Assert.Empty(method.DomainEvents); // no second event
    }

    [Fact]
    public void EraseToken_DestroysTheToken_KeepsTheAuditRow_AndRaisesAnEvent()
    {
        var method = Saved();
        method.ClearDomainEvents();

        method.EraseToken(Now + TimeSpan.FromDays(30));

        Assert.Equal(string.Empty, method.Token.Value);
        Assert.Equal(string.Empty, method.TokenHash);
        Assert.Equal("Visa", method.Display.Brand); // the audit row survives
        Assert.IsType<BillingMethodTokenErased>(Assert.Single(method.DomainEvents));
    }

    [Fact]
    public void EraseToken_IsIdempotent_ErasingAnAlreadyEmptyTokenRaisesNothing()
    {
        var method = Saved();
        method.EraseToken(Now);
        method.ClearDomainEvents();

        method.EraseToken(Now + TimeSpan.FromDays(1)); // repeat

        Assert.Empty(method.DomainEvents);
    }
}
