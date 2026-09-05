// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Application;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

// #5149 — Telegram hands contact.phone_number back BOTH with a leading '+' and without one (measured on
// staging: two confirmed numbers, one of each, on the same stand). A plus-less foreign number matched
// neither of AccountPhoneKey's branches and was refused outright, so an ordinary registration by anyone
// outside Ukraine failed with nothing in the log.
//
// Every case below is asserted THROUGH AccountPhoneKey rather than on the returned string alone: the
// claim is not "a '+' was prepended", it is "the number becomes a usable account key", and a test of the
// helper's own output would still pass if the key type stopped accepting the result.
public sealed class TelegramVouchedPhoneTests
{
    [Theory]
    [InlineData("48501234567", "+48501234567")]      // Poland — rejected outright before this fix
    [InlineData("12025550123", "+12025550123")]      // United States
    [InlineData("447700900123", "+447700900123")]    // United Kingdom
    [InlineData("380501234567", "+380501234567")]    // Ukraine — the shape that always worked, unchanged
    public void PlusLessNumberFromTelegram_BecomesTheKeyItAlreadyWas(string vouched, string expectedKey)
    {
        Assert.True(AccountPhoneKey.TryCreate(TelegramVouchedPhone.ToInternational(vouched), out var key));
        Assert.Equal(expectedKey, key.Value);
    }

    // THE CONTROL THE FIX DEPENDS ON, and without it the theory above proves the wrong thing: the same
    // digits, TYPED by a person instead of vouched for by Telegram, must still be refused. If a foreign
    // national number were becoming a key on its own, the theory would pass with the helper deleted.
    [Theory]
    [InlineData("48501234567")]
    [InlineData("12025550123")]
    [InlineData("447700900123")]
    public void TheSameDigitsTypedByHand_AreStillRefused(string typed)
    {
        Assert.False(AccountPhoneKey.TryCreate(typed, out _));
    }

    // Telegram sends both forms; the one that already carries a '+' must survive untouched rather than
    // acquiring a second one.
    [Fact]
    public void NumberThatAlreadyCarriesThePlus_IsLeftAlone()
    {
        Assert.Equal("+48501234567", TelegramVouchedPhone.ToInternational("+48501234567"));
        Assert.Equal("+48501234567", TelegramVouchedPhone.ToInternational("  +48501234567  "));
    }

    // Tesseract's review question on PR #5174, answered by measurement rather than by expectation —
    // which is the whole lesson of this issue, where BOTH input forms were found by measuring and
    // neither by predicting. A '00' international prefix would become "+00380…", which is not a key.
    // It is refused BOTH before and after this change, so the helper introduces no regression: without
    // the '+' the Ukrainian completion strips one leading zero and is left with 13 digits against the 9
    // it requires; with the '+' the leading zero is refused outright (no E.164 country code starts with
    // one). The case is asserted rather than reasoned about, so a future change to either branch cannot
    // quietly start accepting it.
    [Theory]
    [InlineData("00380671234567")]
    [InlineData("0048501234567")]
    public void DoubleZeroInternationalPrefix_IsRefusedBeforeAndAfter(string vouched)
    {
        Assert.False(AccountPhoneKey.TryCreate(vouched, out _));
        Assert.False(AccountPhoneKey.TryCreate(TelegramVouchedPhone.ToInternational(vouched), out _));
    }

    // Nothing to vouch for is passed through unchanged, so the caller's own "unparseable number" branch
    // reports it — returning a bare "+" would turn a missing number into a malformed one and lose which
    // of the two happened.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AbsentNumber_IsNotTurnedIntoALonePlus(string? raw)
    {
        Assert.Equal(raw, TelegramVouchedPhone.ToInternational(raw));
    }
}
