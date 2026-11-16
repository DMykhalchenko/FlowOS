using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public class PhoneVerificationCodeHandlersTests
{
    private const string RawPhone = "+380671234567";
    private static readonly DateTimeOffset Now = new(2026, 9, 5, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Send_IssuesAndSendsACode_WhenTheProviderIsConfigured()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var sender = new FakeSmsSender();
        var handler = new SendPhoneVerificationCodeHandler(repository, sender, FixedClock(Now));

        await handler.HandleAsync(new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None);

        var stored = Assert.Single(repository.Stored);
        var sent = Assert.Single(sender.Sent);
        Assert.Equal("+380671234567", sent.To);
        Assert.Contains(stored.Code, sent.Text);
    }

    [Fact]
    public async Task Send_ThrowsInvalidPhone_ForAnUnparsableNumber()
    {
        var handler = new SendPhoneVerificationCodeHandler(
            new FakePhoneVerificationCodeRepository(), new FakeSmsSender(), FixedClock(Now));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new SendPhoneVerificationCodeCommand("not-a-phone", PhoneOtpPurpose.PhoneOwnership), CancellationToken.None));

        Assert.Equal("account.phone_key_invalid", ex.Message);
    }

    [Fact]
    public async Task Send_ThrowsProviderNotConfigured_RatherThanMintingACodeNobodyReceives()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var sender = new FakeSmsSender { IsConfigured = false };
        var handler = new SendPhoneVerificationCodeHandler(repository, sender, FixedClock(Now));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None));

        Assert.Equal("auth.sms_provider_not_configured", ex.Message);
        Assert.Empty(repository.Stored);
    }

    [Fact]
    public async Task Send_ThrowsSendFailed_WhenTheProviderRejectsTheMessage()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var sender = new FakeSmsSender { NextSendSucceeds = false };
        var handler = new SendPhoneVerificationCodeHandler(repository, sender, FixedClock(Now));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None));

        Assert.Equal("auth.phone_otp_send_failed", ex.Message);
        // The row is still persisted — a transient send failure does not erase the fact a code exists;
        // it simply expires unused, which is the correct fate for a code nobody actually received.
        Assert.Single(repository.Stored);
    }

    // #5299 — the path recovery uses when Telegram could not deliver a code it already issued: text THAT
    // code, do not mint a second one. Asserted on the repository as well as the sender, because "no
    // second row" is the whole point — a version that quietly re-issued would still text a working code
    // and pass an assertion about the SMS alone.
    [Fact]
    public async Task SendIssued_TextsTheExistingCode_WithoutMintingASecondOne()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var sender = new FakeSmsSender();
        var handler = new SendPhoneVerificationCodeHandler(repository, sender, FixedClock(Now));
        var otp = await handler.IssueAsync(AccountPhoneKey.Create(RawPhone), PhoneOtpPurpose.PhoneOwnership, CancellationToken.None);

        await handler.SendIssuedAsync(otp, CancellationToken.None);

        Assert.Single(repository.Stored);
        var sent = Assert.Single(sender.Sent);
        Assert.Equal(RawPhone, sent.To);
        Assert.Contains(otp.Code, sent.Text);
    }

    // The contract that keeps "deliver a code that already exists" from becoming "spend money on a code
    // that cannot work": a spent or expired row is refused rather than texted. Raised in review of #5299
    // — today's only caller issues the code microseconds earlier, so this guard exists for the resend
    // and retry callers the method's shape invites.
    [Fact]
    public async Task SendIssued_RefusesACodeThatIsNoLongerRedeemable_RatherThanPayingForADeadOne()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var sender = new FakeSmsSender();
        var handler = new SendPhoneVerificationCodeHandler(repository, sender, FixedClock(Now));
        var otp = await handler.IssueAsync(AccountPhoneKey.Create(RawPhone), PhoneOtpPurpose.PhoneOwnership, CancellationToken.None);
        otp.Verify(otp.Code, Now);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.SendIssuedAsync(otp, CancellationToken.None));

        Assert.Equal("auth.phone_otp_not_redeemable", ex.Message);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task Verify_WithTheCorrectCode_ConfirmsAnExistingAccountAndReturnsThePhone()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var confirmation = new FakeAccountPhoneConfirmation();
        var phone = AccountPhoneKey.Create(RawPhone);
        confirmation.RegisterExistingAccount(phone);
        var sendHandler = new SendPhoneVerificationCodeHandler(repository, new FakeSmsSender(), FixedClock(Now));
        await sendHandler.HandleAsync(new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None);
        var issuedCode = repository.Stored.Single().Code;

        var verifyHandler = new VerifyPhoneVerificationCodeHandler(repository, confirmation, FixedClock(Now));
        var result = await verifyHandler.HandleAsync(
            new VerifyPhoneVerificationCodeCommand(RawPhone, issuedCode), CancellationToken.None);

        Assert.Equal(phone, result);
        Assert.Contains(phone, confirmation.Confirmed);
    }

    [Fact]
    public async Task Verify_WithNoAccountYet_StillReturnsTheConfirmedPhone_ButConfirmsNothing()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var confirmation = new FakeAccountPhoneConfirmation(); // no account registered — registration door
        var sendHandler = new SendPhoneVerificationCodeHandler(repository, new FakeSmsSender(), FixedClock(Now));
        await sendHandler.HandleAsync(new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None);
        var issuedCode = repository.Stored.Single().Code;

        var verifyHandler = new VerifyPhoneVerificationCodeHandler(repository, confirmation, FixedClock(Now));
        var result = await verifyHandler.HandleAsync(
            new VerifyPhoneVerificationCodeCommand(RawPhone, issuedCode), CancellationToken.None);

        Assert.Equal(AccountPhoneKey.Create(RawPhone), result);
        Assert.Empty(confirmation.Confirmed);
    }

    [Fact]
    public async Task Verify_ThrowsNotFound_WhenNoCodeWasEverSentToThisPhone()
    {
        var handler = new VerifyPhoneVerificationCodeHandler(
            new FakePhoneVerificationCodeRepository(), new FakeAccountPhoneConfirmation(), FixedClock(Now));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new VerifyPhoneVerificationCodeCommand(RawPhone, "123456"), CancellationToken.None));

        Assert.Equal("auth.phone_otp_not_found", ex.Message);
    }

    [Fact]
    public async Task Verify_WithAWrongCode_IsRefused_AndConfirmsNothing()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var confirmation = new FakeAccountPhoneConfirmation();
        confirmation.RegisterExistingAccount(AccountPhoneKey.Create(RawPhone));
        var sendHandler = new SendPhoneVerificationCodeHandler(repository, new FakeSmsSender(), FixedClock(Now));
        await sendHandler.HandleAsync(new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None);
        var issuedCode = repository.Stored.Single().Code;
        var wrongCode = issuedCode == "000000" ? "111111" : "000000";

        var verifyHandler = new VerifyPhoneVerificationCodeHandler(repository, confirmation, FixedClock(Now));
        var ex = await Assert.ThrowsAsync<PhoneOtpRefusedException>(
            () => verifyHandler.HandleAsync(new VerifyPhoneVerificationCodeCommand(RawPhone, wrongCode), CancellationToken.None));

        Assert.Equal("auth.phone_otp_incorrect", ex.Message);
        Assert.Empty(confirmation.Confirmed);
    }

    // A number that only CHANGED mid-flow (a new code requested for a different number) must not let a
    // stale guess against the OLD number's code resolve to the caller's currently-typed value — the
    // repository is looked up by the phone actually passed to Verify, not by whichever code is freshest
    // overall.
    [Fact]
    public async Task Verify_NeverMatchesACodeIssuedForADifferentPhone()
    {
        const string otherPhone = "+380509876543";
        var repository = new FakePhoneVerificationCodeRepository();
        var sendHandler = new SendPhoneVerificationCodeHandler(repository, new FakeSmsSender(), FixedClock(Now));
        await sendHandler.HandleAsync(new SendPhoneVerificationCodeCommand(otherPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None);
        var codeForOtherPhone = repository.Stored.Single().Code;

        var verifyHandler = new VerifyPhoneVerificationCodeHandler(
            repository, new FakeAccountPhoneConfirmation(), FixedClock(Now));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => verifyHandler.HandleAsync(
                new VerifyPhoneVerificationCodeCommand(RawPhone, codeForOtherPhone), CancellationToken.None));

        Assert.Equal("auth.phone_otp_not_found", ex.Message);
    }

    // #6214 — the #5413 hazard PhoneOtpPurpose.UnauthenticatedBooking exists to close: a code minted for
    // one flow must never be found by a Verify scoped to a DIFFERENT flow for the same phone, even though
    // both codes live in the same FindLatestAsync(phone, purpose) lookup keyed on the same number.
    [Fact]
    public async Task Verify_ForUnauthenticatedBooking_NeverMatchesACodeIssuedForPhoneOwnership()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var sendHandler = new SendPhoneVerificationCodeHandler(repository, new FakeSmsSender(), FixedClock(Now));
        await sendHandler.HandleAsync(
            new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None);
        var codeForOwnership = repository.Stored.Single().Code;

        var verifyHandler = new VerifyPhoneVerificationCodeHandler(
            repository, new FakeAccountPhoneConfirmation(), FixedClock(Now));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => verifyHandler.HandleAsync(
                new VerifyPhoneVerificationCodeCommand(RawPhone, codeForOwnership, PhoneOtpPurpose.UnauthenticatedBooking),
                CancellationToken.None));

        Assert.Equal("auth.phone_otp_not_found", ex.Message);
    }

    // The other half: a booking code verifies correctly under its own purpose, and — because no
    // FlowOSUser exists yet for a brand-new visitor — confirms no account, matching the
    // "no account yet" behaviour PhoneOwnership already has for the registration door.
    [Fact]
    public async Task Verify_ForUnauthenticatedBooking_WithTheCorrectCode_ReturnsThePhone_AndConfirmsNoAccount()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var confirmation = new FakeAccountPhoneConfirmation();
        var sendHandler = new SendPhoneVerificationCodeHandler(repository, new FakeSmsSender(), FixedClock(Now));
        await sendHandler.HandleAsync(
            new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.UnauthenticatedBooking), CancellationToken.None);
        var issuedCode = repository.Stored.Single().Code;

        var verifyHandler = new VerifyPhoneVerificationCodeHandler(repository, confirmation, FixedClock(Now));
        var result = await verifyHandler.HandleAsync(
            new VerifyPhoneVerificationCodeCommand(RawPhone, issuedCode, PhoneOtpPurpose.UnauthenticatedBooking),
            CancellationToken.None);

        Assert.Equal(AccountPhoneKey.Create(RawPhone), result);
        Assert.Empty(confirmation.Confirmed);
    }

    // The returning-visitor case: a number that already keys an account still gets that account's
    // confirmation flipped when the SAME phone proves receipt through the booking door — the fact proven
    // is the same regardless of which door asked, matching PhoneOwnership's own behaviour exactly.
    [Fact]
    public async Task Verify_ForUnauthenticatedBooking_WithAnExistingAccountOnThatNumber_StillConfirmsIt()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var confirmation = new FakeAccountPhoneConfirmation();
        var phone = AccountPhoneKey.Create(RawPhone);
        confirmation.RegisterExistingAccount(phone);
        var sendHandler = new SendPhoneVerificationCodeHandler(repository, new FakeSmsSender(), FixedClock(Now));
        await sendHandler.HandleAsync(
            new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.UnauthenticatedBooking), CancellationToken.None);
        var issuedCode = repository.Stored.Single().Code;

        var verifyHandler = new VerifyPhoneVerificationCodeHandler(repository, confirmation, FixedClock(Now));
        var result = await verifyHandler.HandleAsync(
            new VerifyPhoneVerificationCodeCommand(RawPhone, issuedCode, PhoneOtpPurpose.UnauthenticatedBooking),
            CancellationToken.None);

        Assert.Equal(phone, result);
        Assert.Contains(phone, confirmation.Confirmed);
    }

    // #7496/DEC-282 item 4 — the resend interval is the server's, per number AND purpose.
    [Fact]
    public async Task Send_RefusesAResendBeforeSixtySeconds_ForTheBookingPurpose_WithTheSecondsLeft()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var sender = new FakeSmsSender();
        var first = new SendPhoneVerificationCodeHandler(repository, sender, FixedClock(Now));
        var command = new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.UnauthenticatedBooking);
        await first.HandleAsync(command, CancellationToken.None);

        var tooSoon = new SendPhoneVerificationCodeHandler(repository, sender, FixedClock(Now.AddSeconds(18)));
        var ex = await Assert.ThrowsAsync<PhoneOtpRefusedException>(() => tooSoon.HandleAsync(command, CancellationToken.None));

        Assert.Equal("auth.phone_otp_resend_too_soon", ex.Message);
        Assert.Equal(42, ex.RetryAfterSeconds);
        Assert.Single(repository.Stored);
        Assert.Single(sender.Sent);
    }

    [Fact]
    public async Task Send_AllowsAResendAfterSixtySeconds_ForTheBookingPurpose()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var sender = new FakeSmsSender();
        var command = new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.UnauthenticatedBooking);
        await new SendPhoneVerificationCodeHandler(repository, sender, FixedClock(Now)).HandleAsync(command, CancellationToken.None);

        await new SendPhoneVerificationCodeHandler(repository, sender, FixedClock(Now.AddSeconds(60)))
            .HandleAsync(command, CancellationToken.None);

        Assert.Equal(2, repository.Stored.Count);
    }

    [Fact]
    public async Task Send_KeepsNoServerInterval_ForSignIn()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var sender = new FakeSmsSender();
        var handler = new SendPhoneVerificationCodeHandler(repository, sender, FixedClock(Now));
        var command = new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.PhoneOwnership);

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(2, repository.Stored.Count);
    }

    [Fact]
    public async Task Send_TheBookingInterval_IsPerNumber_AndPerPurpose()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var sender = new FakeSmsSender();
        var handler = new SendPhoneVerificationCodeHandler(repository, sender, FixedClock(Now));
        await handler.HandleAsync(
            new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.UnauthenticatedBooking), CancellationToken.None);

        await handler.HandleAsync(
            new SendPhoneVerificationCodeCommand("+380501234567", PhoneOtpPurpose.UnauthenticatedBooking), CancellationToken.None);
        await handler.HandleAsync(
            new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None);

        Assert.Equal(3, repository.Stored.Count);
    }

    [Fact]
    public async Task Verify_AWrongBookingCode_CarriesTheAttemptsLeft_AndTheThirdLocksIt()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var phone = AccountPhoneKey.Create(RawPhone);
        await repository.AddAsync(
            PhoneVerificationCode.Issue(phone, PhoneOtpPurpose.UnauthenticatedBooking, "123456", Now), CancellationToken.None);
        var verify = new VerifyPhoneVerificationCodeHandler(repository, new FakeAccountPhoneConfirmation(), FixedClock(Now));
        var wrong = new VerifyPhoneVerificationCodeCommand(RawPhone, "000000", PhoneOtpPurpose.UnauthenticatedBooking);

        var left = new List<int?>();
        for (var i = 0; i < 3; i++)
            left.Add((await Assert.ThrowsAsync<PhoneOtpRefusedException>(() => verify.HandleAsync(wrong, CancellationToken.None))).AttemptsLeft);

        Assert.Equal([2, 1, 0], left);
        var locked = await Assert.ThrowsAsync<InvalidOperationException>(() => verify.HandleAsync(
            wrong with { Code = "123456" }, CancellationToken.None));
        Assert.Equal("auth.phone_otp_attempts_exceeded", locked.Message);
    }

    private static TimeProvider FixedClock(DateTimeOffset now) => new FakeTimeProvider(now);

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
