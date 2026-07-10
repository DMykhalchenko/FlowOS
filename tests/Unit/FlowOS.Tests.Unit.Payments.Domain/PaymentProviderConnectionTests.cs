using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

public sealed class PaymentProviderConnectionTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static ProviderCredential Credential(string cipherText = "ciphertext") => new(cipherText);

    private static PaymentProviderConnection Connected() =>
        PaymentProviderConnection.Connect(Tenant, PaymentProvider.Monobank, Credential(), payoutDestination: null, UserId, Now);

    [Fact]
    public void Connect_ValidInput_EmitsPaymentProviderConnected()
    {
        var c = Connected();
        Assert.Equal(PaymentProviderConnectionStatus.Connected, c.Status);
        Assert.Equal(1, c.CredentialVersion);
        Assert.Single(c.DomainEvents.OfType<PaymentProviderConnected>());
    }

    [Fact]
    public void Connect_EmptyCredential_Throws()
        => Assert.Throws<InvalidOperationException>(
            () => PaymentProviderConnection.Connect(Tenant, PaymentProvider.Monobank, new ProviderCredential(""), null, UserId, Now));

    [Fact]
    public void Connect_PayoutDestinationWithEmptyDisplay_Throws()
        => Assert.Throws<InvalidOperationException>(
            () => PaymentProviderConnection.Connect(Tenant, PaymentProvider.Monobank, Credential(),
                new PayoutDestination("", null), UserId, Now));

    [Fact]
    public void RotateCredential_WhenConnected_IncrementsVersionAndEmitsEvent()
    {
        var c = Connected();
        c.RotateCredential(Credential("new-ciphertext"), Now);

        Assert.Equal(2, c.CredentialVersion);
        Assert.Equal("new-ciphertext", c.CredentialRef.CipherText);
        Assert.Single(c.DomainEvents.OfType<PaymentProviderCredentialRotated>());
    }

    [Fact]
    public void RotateCredential_WhenDisconnected_Throws()
    {
        var c = Connected();
        c.Disconnect(Now);
        Assert.Throws<InvalidOperationException>(() => c.RotateCredential(Credential("x"), Now));
    }

    [Fact]
    public void SetPayoutDestination_WhenConnected_EmitsPayoutDestinationUpdated()
    {
        var c = Connected();
        c.SetPayoutDestination(new PayoutDestination("IBAN •• 4821", "ФОП Іванов І.І."), Now);

        Assert.Equal("IBAN •• 4821", c.PayoutDestination!.Value.MaskedAccountDisplay);
        Assert.Single(c.DomainEvents.OfType<PayoutDestinationUpdated>());
    }

    [Fact]
    public void SetPayoutDestination_WhenDisconnected_Throws()
    {
        var c = Connected();
        c.Disconnect(Now);
        Assert.Throws<InvalidOperationException>(
            () => c.SetPayoutDestination(new PayoutDestination("IBAN •• 4821", null), Now));
    }

    [Fact]
    public void Disconnect_WhenConnected_ClearsCredentialAndEmitsEvent()
    {
        var c = Connected();
        c.Disconnect(Now, "user_requested");

        Assert.Equal(PaymentProviderConnectionStatus.Disconnected, c.Status);
        Assert.Equal(string.Empty, c.CredentialRef.CipherText);
        Assert.Equal(Now, c.DisconnectedAt);
        Assert.Single(c.DomainEvents.OfType<PaymentProviderDisconnected>());
    }

    [Fact]
    public void Disconnect_IsIdempotentOnRepeat()
    {
        var c = Connected();
        c.Disconnect(Now);
        c.Disconnect(Now); // second call must not throw or emit a second event

        Assert.Single(c.DomainEvents.OfType<PaymentProviderDisconnected>());
    }

    [Fact]
    public void Reconnect_AfterDisconnect_TransitionsToConnectedAndIncrementsVersion()
    {
        var c = Connected();
        c.Disconnect(Now);
        c.Reconnect(Credential("rotated-ciphertext"), null, UserId, Now);

        Assert.Equal(PaymentProviderConnectionStatus.Connected, c.Status);
        Assert.Equal(2, c.CredentialVersion);
        Assert.Null(c.DisconnectedAt);
        Assert.Equal(2, c.DomainEvents.OfType<PaymentProviderConnected>().Count());
    }

    [Fact]
    public void Reconnect_WhenAlreadyConnected_Throws()
    {
        var c = Connected();
        Assert.Throws<InvalidOperationException>(() => c.Reconnect(Credential("x"), null, UserId, Now));
    }

    [Fact]
    public void CredentialRef_ToString_NeverExposesCipherText()
    {
        var credential = Credential("super-secret-token");
        Assert.Equal("[REDACTED]", credential.ToString());
    }
}
