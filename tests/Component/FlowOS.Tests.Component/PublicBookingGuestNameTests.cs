// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;
using Xunit;

namespace FlowOS.Tests.Component;

// #6215/#6901 — the unauthenticated booking form's single "name" field needs a non-blank FirstName;
// a single word is a complete name and leaves LastName empty (the guest path creates its Client with
// lastNameOptional). Validating BEFORE the OTP is sent is the whole point — see PublicBookingGuestName.
public sealed class PublicBookingGuestNameTests
{
    [Theory]
    [InlineData("Ada Lovelace", "Ada", "Lovelace")]
    [InlineData("  Ada   Lovelace  ", "Ada", "Lovelace  ")]
    [InlineData("Ada Countess Lovelace", "Ada", "Countess Lovelace")]
    public void TwoOrMoreWords_SplitsOnTheFirstSpace(string fullName, string expectedFirst, string expectedLast)
    {
        var ok = PublicBookingGuestName.TrySplit(fullName, out var first, out var last);

        Assert.True(ok);
        Assert.Equal(expectedFirst, first);
        Assert.Equal(expectedLast.Trim(), last);
    }

    [Theory]
    [InlineData("Ada", "Ada")]
    [InlineData("  Ada   ", "Ada")]
    public void SingleWord_IsAFirstNameWithNoLastName(string fullName, string expectedFirst)
    {
        var ok = PublicBookingGuestName.TrySplit(fullName, out var first, out var last);

        Assert.True(ok);
        Assert.Equal(expectedFirst, first);
        Assert.Equal(string.Empty, last);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_Refuses(string? fullName)
    {
        var ok = PublicBookingGuestName.TrySplit(fullName, out var first, out var last);

        Assert.False(ok);
        Assert.Equal(string.Empty, first);
        Assert.Equal(string.Empty, last);
    }
}
