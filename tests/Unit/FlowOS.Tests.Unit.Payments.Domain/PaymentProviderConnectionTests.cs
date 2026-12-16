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
        PaymentProviderConnection.Connect(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, Credential(), payoutDestination: null, UserId, Now);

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
        => Assert.Equal("payment.credential_required", Assert.Throws<InvalidOperationException>(
            () => PaymentProviderConnection.Connect(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, new ProviderCredential(""), null, UserId, Now)).Message);

    [Fact]
    public void Connect_PayoutDestinationWithEmptyDisplay_Throws()
        => Assert.Equal("payment.payout_destination_invalid", Assert.Throws<InvalidOperationException>(
            () => PaymentProviderConnection.Connect(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, Credential(),
                new PayoutDestination("", null), UserId, Now)).Message);

    [Theory]
    [InlineData("IBAN •• 4821")]
    [InlineData("IBAN •• 4821 · ФОП Іванов І.І.")]
    [InlineData("Картка •••• 1902")]
    [InlineData("** 4821")]
    public void Connect_PayoutDisplayInThePositiveFormat_IsAccepted(string display)
    {
        var c = PaymentProviderConnection.Connect(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, Credential(),
            new PayoutDestination(display, null), UserId, Now);

        Assert.Equal(display, c.PayoutDestination!.Value.MaskedAccountDisplay);
    }

    [Theory]
    [InlineData("UA213223130000026007233566001")]
    [InlineData("UA21 3223 3130 0002 6007 2335 66")]
    [InlineData("UA21 3223 •• 4821")]
    [InlineData("IBAN •• 26007233566001")]
    [InlineData("IBAN •• 482")]
    [InlineData("IBAN •• 4821 · UA213223130000026007233566001")]
    [InlineData("4111 1111 1111 1111")]
    [InlineData("IBAN 4821")]
    [InlineData("IBAN •• 4821\n")]
    [InlineData("IBAN •• ٤٨٢١")]
    [InlineData("")]
    public void Connect_PayoutDisplayOutsideThePositiveFormat_IsRefused(string display)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => PaymentProviderConnection.Connect(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, Credential(),
                new PayoutDestination(display, null), UserId, Now));

        Assert.Equal("payment.payout_destination_invalid", ex.Message);
    }

    [Fact]
    public void SetPayoutDestination_WithAFullIban_IsRefused_AndKeepsTheStoredDestination()
    {
        var c = Connected();
        c.SetPayoutDestination(new PayoutDestination("IBAN •• 4821", null), Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => c.SetPayoutDestination(new PayoutDestination("UA213223130000026007233566001", null), Now));

        Assert.Equal("payment.payout_destination_invalid", ex.Message);
        Assert.Equal("IBAN •• 4821", c.PayoutDestination!.Value.MaskedAccountDisplay);
    }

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
        Assert.Equal("payment.provider_not_connected",
            Assert.Throws<InvalidOperationException>(() => c.RotateCredential(Credential("x"), Now)).Message);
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
        var error = Assert.Throws<InvalidOperationException>(
            () => c.SetPayoutDestination(new PayoutDestination("IBAN •• 4821", null), Now));
        Assert.Equal("payment.provider_not_connected", error.Message);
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
        Assert.Equal("payment.provider_already_connected",
            Assert.Throws<InvalidOperationException>(() => c.Reconnect(Credential("x"), null, UserId, Now)).Message);
    }

    // #3388 — LastVerifiedAt was declared, mapped and projected with no writer anywhere, so it read as
    // "confirmed working" while being incapable of ever being true.
    [Fact]
    public void Connect_LeavesLastVerifiedAtUnset()
    {
        Assert.Null(Connected().LastVerifiedAt);
    }

    [Fact]
    public void MarkVerified_StampsLastVerifiedAtAndEmitsEvent()
    {
        var c = Connected();
        var verifiedAt = Now.AddMinutes(5);
        c.MarkVerified(verifiedAt);

        Assert.Equal(verifiedAt, c.LastVerifiedAt);
        Assert.Single(c.DomainEvents.OfType<PaymentProviderVerified>());
    }

    // UpdatedAt means "the configuration last changed". Verification fires on ordinary payment traffic, so
    // bumping it would quietly redefine the field as "last payment callback".
    [Fact]
    public void MarkVerified_DoesNotTouchUpdatedAt()
    {
        var c = Connected();
        c.MarkVerified(Now.AddHours(3));

        Assert.Equal(Now, c.UpdatedAt);
    }

    [Fact]
    public void Disconnect_ClearsVerification()
    {
        var c = Connected();
        c.MarkVerified(Now);
        c.Disconnect(Now);

        Assert.Null(c.LastVerifiedAt);
    }

    [Fact]
    public void MarkVerified_OnRepeat_AdvancesToTheLatestProof()
    {
        var c = Connected();
        c.MarkVerified(Now.AddMinutes(1));
        c.MarkVerified(Now.AddMinutes(9));

        Assert.Equal(Now.AddMinutes(9), c.LastVerifiedAt);
    }

    [Fact]
    public void MarkVerified_WhenDisconnected_Throws()
    {
        var c = Connected();
        c.Disconnect(Now);

        Assert.Equal("payment.provider_not_connected",
            Assert.Throws<InvalidOperationException>(() => c.MarkVerified(Now)).Message);
    }

    // A disconnected connection carries no live credential, so whatever the provider once accepted says
    // nothing about now — the stale stamp must not survive the reconnect that replaces the credential.
    [Fact]
    public void Reconnect_DoesNotInheritThePreviousCredentialsVerification()
    {
        var c = Connected();
        c.MarkVerified(Now);
        c.Disconnect(Now);
        c.Reconnect(Credential("rotated-ciphertext"), null, UserId, Now);

        Assert.Null(c.LastVerifiedAt);
    }

    // #10997 — the provider's test status marks the connection, its real one clears it, and a repeat changes nothing.
    [Fact]
    public void RecordProviderMode_FollowsWhatTheProviderLastSaid()
    {
        var c = Connected();

        Assert.False(c.RecordProviderMode(testMode: false, Now));
        Assert.True(c.RecordProviderMode(testMode: true, Now));
        Assert.False(c.RecordProviderMode(testMode: true, Now.AddDays(1)));
        Assert.Equal(Now, c.TestModeSeenAt);
        Assert.True(c.RecordProviderMode(testMode: false, Now.AddDays(2)));
        Assert.Null(c.TestModeSeenAt);
    }

    [Fact]
    public void TestModeSeen_BelongsToTheCredential_SoEveryReplacementClearsIt()
    {
        var rotated = Connected();
        rotated.RecordProviderMode(testMode: true, Now);
        rotated.RotateCredential(Credential("rotated-ciphertext"), Now);
        Assert.Null(rotated.TestModeSeenAt);

        var dropped = Connected();
        dropped.RecordProviderMode(testMode: true, Now);
        dropped.Disconnect(Now);
        Assert.Null(dropped.TestModeSeenAt);
    }

    [Fact]
    public void RotateCredential_ClearsTheOldCredentialsVerification()
    {
        var c = Connected();
        c.MarkVerified(Now);
        c.RotateCredential(Credential("rotated-ciphertext"), Now);

        Assert.Null(c.LastVerifiedAt);
    }

    [Fact]
    public void CredentialRef_ToString_NeverExposesCipherText()
    {
        var credential = Credential("super-secret-token");
        Assert.Equal("[REDACTED]", credential.ToString());
    }
}
