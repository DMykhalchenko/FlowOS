using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #5147 — DEC-117's SMS reserve channel. A typed phone number becomes the account key only once one of
// these is verified, so these pin exactly what the aggregate itself refuses: reuse, expiry, a wrong
// guess past the attempt ceiling — and confirm a correct guess within the ceiling still succeeds.
public sealed class PhoneVerificationCodeTests
{
    private static readonly AccountPhoneKey Phone = AccountPhoneKey.Create("+380671234567");
    private static readonly DateTimeOffset Now = new(2026, 9, 5, 10, 0, 0, TimeSpan.Zero);

    private static PhoneVerificationCode Issue(string code = "123456") =>
        PhoneVerificationCode.Issue(Phone, PhoneOtpPurpose.PhoneOwnership, code, Now);

    [Fact]
    public void Verify_WithTheCorrectCode_Succeeds()
    {
        var otp = Issue();

        otp.Verify("123456", Now);

        Assert.False(otp.IsRedeemable(Now));
    }

    [Fact]
    public void Verify_Twice_IsRefused()
    {
        var otp = Issue();
        otp.Verify("123456", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => otp.Verify("123456", Now));

        Assert.Equal("auth.phone_otp_already_used", ex.Message);
    }

    [Fact]
    public void Verify_AfterItExpires_IsRefused()
    {
        var otp = Issue();
        var tooLate = Now.Add(PhoneVerificationCode.Lifetime).AddSeconds(1);

        var ex = Assert.Throws<InvalidOperationException>(() => otp.Verify("123456", tooLate));

        Assert.Equal("auth.phone_otp_expired", ex.Message);
        Assert.False(otp.IsRedeemable(tooLate));
    }

    [Fact]
    public void WithinItsLifetime_ItIsRedeemable()
    {
        var otp = Issue();

        Assert.True(otp.IsRedeemable(Now.Add(PhoneVerificationCode.Lifetime).AddSeconds(-1)));
    }

    [Fact]
    public void Verify_WithAWrongCode_IsRefusedAndCountsAgainstTheAttemptCeiling()
    {
        var otp = Issue();

        var ex = Assert.ThrowsAny<InvalidOperationException>(() => otp.Verify("000000", Now));

        Assert.Equal("auth.phone_otp_incorrect", ex.Message);
        Assert.Equal(1, otp.AttemptCount);
        Assert.True(otp.IsRedeemable(Now));
    }

    // THE point of the ceiling: a 6-digit code has only 1,000,000 possibilities, small enough to be worth
    // guessing without one. Nothing here relies on a caller remembering to rate-limit the endpoint.
    [Fact]
    public void Verify_PastTheAttemptCeiling_IsRefusedEvenWithTheCorrectCode()
    {
        var otp = Issue();

        for (var i = 0; i < PhoneVerificationCode.MaxAttempts; i++)
        {
            var ex = Assert.ThrowsAny<InvalidOperationException>(() => otp.Verify("000000", Now));
            Assert.Equal("auth.phone_otp_incorrect", ex.Message);
        }

        Assert.Equal(PhoneVerificationCode.MaxAttempts, otp.AttemptCount);
        Assert.False(otp.IsRedeemable(Now));

        var lockedOut = Assert.Throws<InvalidOperationException>(() => otp.Verify("123456", Now));
        Assert.Equal("auth.phone_otp_attempts_exceeded", lockedOut.Message);
    }

    [Fact]
    public void GenerateCode_IsAlwaysSixDigits()
    {
        for (var i = 0; i < 200; i++)
        {
            var code = PhoneVerificationCode.GenerateCode();

            Assert.Equal(6, code.Length);
            Assert.True(code.All(char.IsDigit));
        }
    }

    private static PhoneVerificationCode IssueFor(PhoneOtpPurpose purpose) =>
        PhoneVerificationCode.Issue(Phone, purpose, "123456", Now);

    // #7496/DEC-282 item 3 — the attempts are a parameter of the purpose: the booking form's code locks on the third
    // wrong guess and says so, every other purpose keeps the five it always had.
    [Fact]
    public void UnauthenticatedBooking_LocksOnTheThirdWrongCode_AndEachAnswerCarriesTheAttemptsLeft()
    {
        var otp = IssueFor(PhoneOtpPurpose.UnauthenticatedBooking);

        var first = Assert.Throws<PhoneOtpRefusedException>(() => otp.Verify("000000", Now));
        var second = Assert.Throws<PhoneOtpRefusedException>(() => otp.Verify("000000", Now));
        var third = Assert.Throws<PhoneOtpRefusedException>(() => otp.Verify("000000", Now));

        Assert.Equal(2, first.AttemptsLeft);
        Assert.Equal(1, second.AttemptsLeft);
        Assert.Equal(0, third.AttemptsLeft);
        Assert.Equal("auth.phone_otp_incorrect", third.Message);
        Assert.False(otp.IsRedeemable(Now));

        var lockedOut = Assert.Throws<InvalidOperationException>(() => otp.Verify("123456", Now));
        Assert.Equal("auth.phone_otp_attempts_exceeded", lockedOut.Message);
    }

    [Fact]
    public void UnauthenticatedBooking_AcceptsTheCorrectCode_OnTheThirdAttempt()
    {
        var otp = IssueFor(PhoneOtpPurpose.UnauthenticatedBooking);
        Assert.Throws<PhoneOtpRefusedException>(() => otp.Verify("000000", Now));
        Assert.Throws<PhoneOtpRefusedException>(() => otp.Verify("000000", Now));

        otp.Verify("123456", Now);

        Assert.Equal(3, otp.AttemptCount);
    }

    [Theory]
    [InlineData(PhoneOtpPurpose.PhoneOwnership)]
    [InlineData(PhoneOtpPurpose.AccountKeyPhoneChange)]
    [InlineData(PhoneOtpPurpose.ConductorAddsParticipant)]
    [InlineData(PhoneOtpPurpose.AccountEmailChange)]
    public void EveryOtherPurpose_KeepsFiveAttempts(PhoneOtpPurpose purpose)
    {
        var otp = IssueFor(purpose);

        for (var attemptsLeft = 4; attemptsLeft >= 0; attemptsLeft--)
        {
            var ex = Assert.Throws<PhoneOtpRefusedException>(() => otp.Verify("000000", Now));
            Assert.Equal(attemptsLeft, ex.AttemptsLeft);
        }

        Assert.Equal(5, otp.MaxAttemptsAllowed);
        Assert.False(otp.IsRedeemable(Now));
    }

    [Theory]
    [InlineData(PhoneOtpPurpose.UnauthenticatedBooking, 3)]
    [InlineData(PhoneOtpPurpose.PhoneOwnership, 5)]
    public void AttemptsLeft_StartsAtTheCeilingOfThePurpose(PhoneOtpPurpose purpose, int expected) =>
        Assert.Equal(expected, IssueFor(purpose).AttemptsLeft);

    [Fact]
    public void SecondsUntilResend_CountsDownForTheBookingPurpose_AndIsZeroAfterSixtySeconds()
    {
        var otp = IssueFor(PhoneOtpPurpose.UnauthenticatedBooking);

        Assert.Equal(60, otp.SecondsUntilResend(Now));
        Assert.Equal(42, otp.SecondsUntilResend(Now.AddSeconds(18)));
        Assert.Equal(1, otp.SecondsUntilResend(Now.AddSeconds(59).AddMilliseconds(500)));
        Assert.Equal(0, otp.SecondsUntilResend(Now.AddSeconds(60)));
    }

    [Theory]
    [InlineData(PhoneOtpPurpose.PhoneOwnership)]
    [InlineData(PhoneOtpPurpose.AccountKeyPhoneChange)]
    public void SecondsUntilResend_IsZeroForAPurposeWithNoInterval(PhoneOtpPurpose purpose) =>
        Assert.Equal(0, IssueFor(purpose).SecondsUntilResend(Now));
}
