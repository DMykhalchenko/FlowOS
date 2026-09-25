// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;
using Xunit;

namespace FlowOS.Tests.Component;

// #6215 — the unauthenticated booking form's single "name" field must split into a non-blank
// FirstName AND a non-blank LastName, because the checkbox-OFF branch calls Client.Create, whose
// domain guard throws crm.client_name_required on either half being blank (unlike Client.CreateLinked,
// which tolerates an empty LastName). Validating this BEFORE the OTP is sent is the whole point —
// see PublicBookingGuestName's own doc comment.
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
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ada")]
    [InlineData("Ada   ")]
    public void BlankOrSingleWord_Refuses(string? fullName)
    {
        var ok = PublicBookingGuestName.TrySplit(fullName, out var first, out var last);

        Assert.False(ok);
        Assert.Equal(string.Empty, first);
        Assert.Equal(string.Empty, last);
    }
}
