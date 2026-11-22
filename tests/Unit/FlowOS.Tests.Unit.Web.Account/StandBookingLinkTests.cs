// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Seeding;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// FlowOS#11048 (D9) — the stand derives the personal link of ONE seeded booking from its secret, so the help capture can compute the same `/b/{token}`. The derivation must be the same on both sides, differ by secret and by
// label (a token for one booking says nothing about another), and keep the alphabet and length of a token the product mints.
public sealed class StandBookingLinkTests
{
    private const string Secret = "stand-secret-for-the-link-test-0123456789abcdef";

    [Fact]
    public void Token_IsTheSameForTheSameSecretAndLabel()
    {
        Assert.Equal(StandBookingLink.Token(Secret, "demo-pays"), StandBookingLink.Token(Secret, "demo-pays"));
    }

    [Fact]
    public void Token_DiffersBySecret_AndByLabel()
    {
        var token = StandBookingLink.Token(Secret, "demo-pays");

        Assert.NotEqual(token, StandBookingLink.Token(Secret + "x", "demo-pays"));
        Assert.NotEqual(token, StandBookingLink.Token(Secret, "demo-debt"));
    }

    [Fact]
    public void Token_HasTheLengthAndAlphabetOfAProductToken()
    {
        var token = StandBookingLink.Token(Secret, "demo-pays");

        Assert.Equal(43, token.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", token);
    }

    [Theory]
    [InlineData("", "demo-pays")]
    [InlineData(Secret, " ")]
    public void Token_RefusesAnEmptySecretOrLabel(string secret, string label)
    {
        Assert.ThrowsAny<ArgumentException>(() => StandBookingLink.Token(secret, label));
    }
}
