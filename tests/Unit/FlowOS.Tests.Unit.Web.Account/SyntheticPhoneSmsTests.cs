using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Web.Account;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public class SyntheticPhoneSmsTests
{
    private sealed class RecordingSender : ISmsSender
    {
        public List<SmsMessage> Sent { get; } = [];

        public bool IsConfigured => false;

        public Task<bool> SendAsync(SmsMessage message, CancellationToken cancellationToken)
        {
            Sent.Add(message);
            return Task.FromResult(true);
        }
    }

    [Fact]
    public async Task SyntheticNumber_IsKeptAndNeverReachesTheProvider()
    {
        var inner = new RecordingSender();
        var outbox = new SyntheticSmsOutbox();
        var sender = new SyntheticPhoneSmsSender(inner, outbox);

        var sent = await sender.SendAsync(new SmsMessage("+999000111222", "FlowOS: 123456"), CancellationToken.None);

        Assert.True(sent);
        Assert.Empty(inner.Sent);
        Assert.Equal("FlowOS: 123456", outbox.Latest("+999000111222"));
    }

    // The point of the guard: a real person is never swallowed by the stand.
    [Fact]
    public async Task RealNumber_GoesToTheProviderAndIsNotKept()
    {
        var inner = new RecordingSender();
        var outbox = new SyntheticSmsOutbox();
        var sender = new SyntheticPhoneSmsSender(inner, outbox);

        await sender.SendAsync(new SmsMessage("+380501234567", "FlowOS: 654321"), CancellationToken.None);

        Assert.Single(inner.Sent);
        Assert.Null(outbox.Latest("+380501234567"));
    }

    [Fact]
    public void Sender_ReportsConfiguredEvenWithNoProviderKey()
        => Assert.True(new SyntheticPhoneSmsSender(new RecordingSender(), new SyntheticSmsOutbox()).IsConfigured);

    [Fact]
    public async Task Outbox_KeepsOnlyTheLatestTextPerNumber()
    {
        var outbox = new SyntheticSmsOutbox();
        var sender = new SyntheticPhoneSmsSender(new RecordingSender(), outbox);

        await sender.SendAsync(new SmsMessage("+999000111222", "first"), CancellationToken.None);
        await sender.SendAsync(new SmsMessage("+999000111222", "second"), CancellationToken.None);

        Assert.Equal("second", outbox.Latest("+999000111222"));
    }

    private static readonly string Secret = new('k', VerificationStandSession.MinSecretLength);
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void VerifyPhone_AcceptsAFreshTokenForASyntheticNumber()
    {
        var exp = (Now + TimeSpan.FromMinutes(15)).ToUnixTimeSeconds();

        Assert.True(VerificationStandSession.VerifyPhone(
            Secret, "+999000111222", exp, VerificationStandSession.SignPhone(Secret, "+999000111222", exp), Now));
    }

    [Fact]
    public void VerifyPhone_RefusesARealNumberEvenWithAValidSignature()
    {
        var exp = (Now + TimeSpan.FromMinutes(15)).ToUnixTimeSeconds();

        Assert.False(VerificationStandSession.VerifyPhone(
            Secret, "+380501234567", exp, VerificationStandSession.SignPhone(Secret, "+380501234567", exp), Now));
    }

    // A token minted to sign in as an account must not open the phone-code read, and the other way round.
    [Fact]
    public void Tokens_AreNotInterchangeableBetweenSignInAndPhoneCode()
    {
        var exp = (Now + TimeSpan.FromMinutes(15)).ToUnixTimeSeconds();
        const string subject = "+999000111222";

        Assert.False(VerificationStandSession.VerifyPhone(
            Secret, subject, exp, VerificationStandSession.Sign(Secret, subject, exp), Now));
        Assert.False(VerificationStandSession.Verify(
            Secret, "vstand.host@vstand.flowos.ua", exp, VerificationStandSession.SignPhone(Secret, "vstand.host@vstand.flowos.ua", exp), Now));
    }

    [Fact]
    public void VerifyPhone_RefusesAnExpiredToken()
    {
        var exp = (Now - TimeSpan.FromSeconds(1)).ToUnixTimeSeconds();

        Assert.False(VerificationStandSession.VerifyPhone(
            Secret, "+999000111222", exp, VerificationStandSession.SignPhone(Secret, "+999000111222", exp), Now));
    }
}
