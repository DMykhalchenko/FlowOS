// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Account;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-365 — what a screen or letter may say about an account the reader has not proved they own.
public sealed class PhoneClaimMasksTests
{
    [Theory]
    [InlineData("maria@gmail.com", "m•••@gmail.com")]
    [InlineData("m@gmail.com", "•••@gmail.com")]
    [InlineData("ab@x.io", "a•••@x.io")]
    [InlineData("first.last+tag@sub.example.org", "f•••@sub.example.org")]
    [InlineData("no-at-sign", "•••")]
    [InlineData("@x.io", "•••")]
    public void TheEmail_ShowsAtMostItsFirstCharacterAndItsDomain(string email, string expected)
    {
        Assert.Equal(expected, PhoneClaimMasks.Email(email));
    }

    [Theory]
    [InlineData("+380671112233", "+380 •• ••• 22 33")]
    [InlineData("+380501234567", "+380 •• ••• 45 67")]
    [InlineData("+14155550123", "+141 •• •• 01 23")]
    public void ThePhone_ShowsTheCountryCodeAndTheLastFour_AndNothingBetween(string phone, string expected)
    {
        var masked = PhoneClaimMasks.Phone(AccountPhoneKey.Create(phone));

        Assert.Equal(expected, masked);
        Assert.DoesNotContain(phone.TrimStart('+')[3..^4], masked, StringComparison.Ordinal);
    }
}
