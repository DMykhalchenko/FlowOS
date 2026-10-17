// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// DEC-365 (#7378) — what «Це не я» does to the account that holds the number, and how it recognises a number it holds. «Так, це я» is
// AccountPhoneClaimAdoption (Infrastructure: it asks the conflict lookup first) and is covered end to end in PhoneClaimDoorTests.
public sealed class FlowOSUserPhoneClaimTests
{
    private static readonly AccountPhoneKey Claimed = AccountPhoneKey.Create("+380671112233");

    // An account made before #5135: keyed by its email, carrying a number nobody proved.
    private static FlowOSUser LegacyAccount(string? storedPhone = "+380671112233")
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380990000000"), "old@example.com");
        user.UserName = "old@example.com";
        user.PhoneNumber = storedPhone;
        user.PhoneNumberConfirmed = false;
        return user;
    }

    [Fact]
    public void TheNumberIsComparedCanonically_ALocalSpellingStillCounts()
    {
        var user = LegacyAccount(storedPhone: "0671112233");

        Assert.True(user.HoldsPhone(Claimed));
        Assert.False(user.HoldsPhone(AccountPhoneKey.Create("+380501234567")));
    }

    [Fact]
    public void Releasing_TakesTheNumberOutOfTheProfile_AndLeavesTheKeyAndTheEmail()
    {
        var user = LegacyAccount();

        user.ReleaseClaimedPhone(Claimed);

        Assert.Null(user.PhoneNumber);
        Assert.False(user.PhoneNumberConfirmed);
        Assert.Equal("old@example.com", user.UserName);
        Assert.Equal("old@example.com", user.Email);
        Assert.False(user.HoldsPhone(Claimed));
    }

    [Fact]
    public void Releasing_ANumberTheAccountDoesNotHold_TouchesNothing()
    {
        var user = LegacyAccount(storedPhone: "+380501234567");

        user.ReleaseClaimedPhone(Claimed);

        Assert.Equal("+380501234567", user.PhoneNumber);
    }

    [Fact]
    public void Releasing_Twice_IsHarmless()
    {
        var user = LegacyAccount();

        user.ReleaseClaimedPhone(Claimed);
        user.ReleaseClaimedPhone(Claimed);

        Assert.Null(user.PhoneNumber);
    }
}
