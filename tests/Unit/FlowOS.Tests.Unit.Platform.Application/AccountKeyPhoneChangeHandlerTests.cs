using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #5408/DEC-126 — ChangeAccountKeyPhoneConfirmHandler, mirroring PhoneVerificationCodeHandlersTests'
// shape and reusing its fakes for the OTP half. The one thing worth re-proving here rather than
// trusting by inheritance: this handler goes through PhoneOtpRedemption, the helper extracted from
// VerifyPhoneVerificationCodeHandler for #5408, so the #5147/Zenbook attempt-ceiling fix must still
// hold on this second caller.
public class AccountKeyPhoneChangeHandlerTests
{
    private const string RawPhone = "+380671234567";
    private static readonly Guid ActorId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Now = new(2026, 9, 8, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Confirm_WithTheCorrectCode_MovesTheAccountKey()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var change = new FakeAccountKeyPhoneChange();
        change.RegisterExistingAccount(ActorId, AccountPhoneKey.Create("+380509999999"));
        var sendHandler = new SendPhoneVerificationCodeHandler(repository, new FakeSmsSender(), FixedClock(Now));
        await sendHandler.HandleAsync(new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.AccountKeyPhoneChange), CancellationToken.None);
        var issuedCode = repository.Stored.Single().Code;

        var confirmHandler = new ChangeAccountKeyPhoneConfirmHandler(repository, change, FixedClock(Now));
        var result = await confirmHandler.HandleAsync(
            new ChangeAccountKeyPhoneConfirmCommand(ActorId, RawPhone, issuedCode), CancellationToken.None);

        Assert.Equal(AccountKeyPhoneChangeResult.Succeeded, result);
        var changed = Assert.Single(change.Changed);
        Assert.Equal(ActorId, changed.ActorId);
        Assert.Equal(AccountPhoneKey.Create(RawPhone), changed.Phone);
    }

    [Fact]
    public async Task Confirm_WhenTheNewNumberAlreadyKeysAnotherAccount_RefusesWithoutAPartialWrite()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var change = new FakeAccountKeyPhoneChange();
        change.RegisterExistingAccount(ActorId, AccountPhoneKey.Create("+380509999999"));
        change.RegisterPhoneTakenByAnotherAccount(AccountPhoneKey.Create(RawPhone));
        var sendHandler = new SendPhoneVerificationCodeHandler(repository, new FakeSmsSender(), FixedClock(Now));
        await sendHandler.HandleAsync(new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.AccountKeyPhoneChange), CancellationToken.None);
        var issuedCode = repository.Stored.Single().Code;

        var confirmHandler = new ChangeAccountKeyPhoneConfirmHandler(repository, change, FixedClock(Now));
        var result = await confirmHandler.HandleAsync(
            new ChangeAccountKeyPhoneConfirmCommand(ActorId, RawPhone, issuedCode), CancellationToken.None);

        Assert.Equal(AccountKeyPhoneChangeResult.PhoneAlreadyTaken, result);
        Assert.Empty(change.Changed);
    }

    [Fact]
    public async Task Confirm_ThrowsNotFound_WhenNoCodeWasEverSentToThisNumber()
    {
        var confirmHandler = new ChangeAccountKeyPhoneConfirmHandler(
            new FakePhoneVerificationCodeRepository(), new FakeAccountKeyPhoneChange(), FixedClock(Now));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => confirmHandler.HandleAsync(
            new ChangeAccountKeyPhoneConfirmCommand(ActorId, RawPhone, "123456"), CancellationToken.None));

        Assert.Equal("auth.phone_otp_not_found", ex.Message);
    }

    // #5147/Zenbook regression guard, on this SECOND caller of PhoneOtpRedemption: a wrong guess must
    // still count against PhoneVerificationCode.MaxAttempts, or the ceiling never engages here either.
    [Fact]
    public async Task Confirm_WithAWrongCode_StillCountsAgainstTheAttemptCeiling()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var sendHandler = new SendPhoneVerificationCodeHandler(repository, new FakeSmsSender(), FixedClock(Now));
        await sendHandler.HandleAsync(new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.AccountKeyPhoneChange), CancellationToken.None);
        var issuedCode = repository.Stored.Single().Code;
        var wrongCode = issuedCode == "000000" ? "111111" : "000000";
        var confirmHandler = new ChangeAccountKeyPhoneConfirmHandler(
            repository, new FakeAccountKeyPhoneChange(), FixedClock(Now));

        for (var attempt = 0; attempt < FlowOS.Modules.Platform.Domain.Identity.PhoneVerificationCode.MaxAttempts; attempt++)
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => confirmHandler.HandleAsync(
                new ChangeAccountKeyPhoneConfirmCommand(ActorId, RawPhone, wrongCode), CancellationToken.None));
            Assert.Equal("auth.phone_otp_incorrect", ex.Message);
        }

        // The ceiling has now been reached — even the CORRECT code is refused, and refused with the
        // ceiling's own message rather than "incorrect", which is what proves AttemptCount's in-memory
        // bump actually survived each throw above instead of being discarded (the exact bug #5147 fixed).
        var ceilingEx = await Assert.ThrowsAsync<InvalidOperationException>(() => confirmHandler.HandleAsync(
            new ChangeAccountKeyPhoneConfirmCommand(ActorId, RawPhone, issuedCode), CancellationToken.None));
        Assert.Equal("auth.phone_otp_attempts_exceeded", ceilingEx.Message);
    }

    // #5413 — the reported bug itself, at the handler pair that made it reachable by a STRANGER'S
    // ordinary traffic: an authenticated user starts an account-key phone change to number N (C1
    // minted with AccountKeyPhoneChange purpose), then — before confirming — anyone at all drives the
    // sign-in/recovery door for that SAME number N (C2 minted with PhoneOwnership purpose, newer).
    // Confirming with C1 must still succeed; before the purpose scope, FindLatestAsync(phone) alone
    // would return C2 as "latest for this phone" and reject the legitimate C1.
    [Fact]
    public async Task Confirm_SucceedsWithItsOwnCode_EvenAfterAnUnrelatedPhoneOwnershipDoorMintsANewerOneForTheSamePhone()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var change = new FakeAccountKeyPhoneChange();
        change.RegisterExistingAccount(ActorId, AccountPhoneKey.Create("+380509999999"));
        var sendHandler = new SendPhoneVerificationCodeHandler(repository, new FakeSmsSender(), FixedClock(Now));

        await sendHandler.HandleAsync(
            new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.AccountKeyPhoneChange), CancellationToken.None);
        var accountKeyChangeCode = repository.Stored.Single().Code;

        // A stranger's ordinary sign-in/recovery traffic for the same number, issued AFTER the
        // account-key-change code — the exact race the issue describes.
        var later = Now.AddSeconds(1);
        await sendHandler.HandleAsync(
            new SendPhoneVerificationCodeCommand(RawPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None);
        Assert.Equal(2, repository.Stored.Count);

        var confirmHandler = new ChangeAccountKeyPhoneConfirmHandler(repository, change, FixedClock(later));
        var result = await confirmHandler.HandleAsync(
            new ChangeAccountKeyPhoneConfirmCommand(ActorId, RawPhone, accountKeyChangeCode), CancellationToken.None);

        Assert.Equal(AccountKeyPhoneChangeResult.Succeeded, result);
        var changed = Assert.Single(change.Changed);
        Assert.Equal(ActorId, changed.ActorId);
        Assert.Equal(AccountPhoneKey.Create(RawPhone), changed.Phone);
    }

    private static TimeProvider FixedClock(DateTimeOffset now) => new FakeTimeProvider(now);

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
