// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Platform;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-305 (#7559) — «кому» as the operator sees it: never the whole address.
public sealed class RecipientMaskTests
{
    [Theory]
    [InlineData("+380 67 123 90 11", null, "••• 90 11")]
    [InlineData("+380671239011", "olena@example.com", "••• 90 11")]
    [InlineData(null, "olena@example.com", "o•••@example.com")]
    [InlineData("12", "olena@example.com", "o•••@example.com")]
    [InlineData(null, "broken", "•••")]
    [InlineData(null, "@example.com", "•••")]
    [InlineData(null, null, "•••")]
    public void Of_ShowsOnlyTheTailOfThePhone_OrTheFirstLetterAndDomainOfTheMail(string? phone, string? email, string expected)
        => Assert.Equal(expected, RecipientMask.Of(phone, email));
}
