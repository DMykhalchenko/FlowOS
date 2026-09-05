// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public sealed class AccountPhoneKeyTests
{
    [Theory]
    [InlineData("+380501234567")]
    [InlineData("380501234567")]
    [InlineData("  +380 50 123-4567  ")]
    [InlineData("(380) 50.123.4567")]
    public void TryCreate_EverySpellingOfOneNumberYieldsOneValue(string input)
    {
        Assert.True(AccountPhoneKey.TryCreate(input, out var key));
        Assert.Equal("+380501234567", key.Value);
        Assert.Equal(AccountPhoneKey.Create("+380501234567"), key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-phone")]
    [InlineData("user-380501234567")]   // a valid number wearing unrelated text — filtered away, it
    [InlineData("380501234567@mail")]   // would resolve to somebody else's account
    [InlineData("+380 50 123 456a")]
    [InlineData("0501234567")]         // national form — no country, and no E.164 code starts with '0'
    [InlineData("+0501234567")]        // the same, wearing a '+' it has not earned
    [InlineData("1234567")]            // 7 digits — below the 8-digit floor
    [InlineData("+1234567890123456")]  // 16 digits — above the 15-digit ceiling
    public void TryCreate_Refuses(string? input)
    {
        Assert.False(AccountPhoneKey.TryCreate(input, out _));
    }

    [Fact]
    public void Create_ThrowsDomainErrorOnInvalid()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => AccountPhoneKey.Create("0501234567"));
        Assert.Equal("account.phone_key_invalid", ex.Message);
    }

    // The invariant the whole country-agnostic design rests on: a number a person TYPED is a contact
    // field and never becomes a key. The national form below is valid contact input and must stay so
    // — the control — while the key type refuses it.
    [Fact]
    public void NationalContactNumber_IsValidAsContact_AndRefusedAsKey()
    {
        Assert.True(PhoneNumber.TryCreate("(050) 123-4567", out var contact));
        Assert.Equal("0501234567", contact.Value);

        Assert.False(AccountPhoneKey.TryCreate(contact.Value, out _));
    }

    // A key must not be mintable FROM a contact number, or the invariant above becomes a convention.
    // The string factory is asserted alongside so a reflection probe that found nothing would fail
    // here too, rather than passing for having looked in the wrong place.
    [Fact]
    public void NoConversionFromContactPhoneNumberExists()
    {
        var members = typeof(AccountPhoneKey)
            .GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .OfType<MethodBase>()
            .ToArray();

        Assert.DoesNotContain(
            members,
            m => m.GetParameters().Any(p => p.ParameterType == typeof(PhoneNumber)));

        Assert.Contains(
            members,
            m => m.Name == nameof(AccountPhoneKey.Create)
                 && m.GetParameters().Length == 1
                 && m.GetParameters()[0].ParameterType == typeof(string));
    }
}
