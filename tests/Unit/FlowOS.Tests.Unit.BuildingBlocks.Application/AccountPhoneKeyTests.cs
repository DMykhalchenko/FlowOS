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
    [InlineData("0501234567")]         // DEC-117 — a typed Ukrainian national number now completes too
    [InlineData("050 123 4567")]       // the same, exactly as a person would type it with no JS running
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
    [InlineData("user-380501234567")]  // #5142 — a valid number wearing unrelated text, filtered away it
    [InlineData("380501234567@mail")]  // would resolve to somebody else's account
    [InlineData("+380 50 123 456a")]
    [InlineData("+0501234567")]        // a leading zero wearing a '+' it has not earned
    [InlineData("1234567")]            // 7 digits — below the 8-digit floor
    [InlineData("+1234567890123456")]  // 16 digits — above the 15-digit ceiling
    [InlineData("812345678")]          // 9 digits, no '+', but no UA operator code — not guessed at
    [InlineData("212345678")]          // same — the narrowed 9-digit case (DEC-117), not "0 means Ukraine"
    public void TryCreate_Refuses(string? input)
    {
        Assert.False(AccountPhoneKey.TryCreate(input, out _));
    }

    [Fact]
    public void Create_ThrowsDomainErrorOnInvalid()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => AccountPhoneKey.Create("812345678"));
        Assert.Equal("account.phone_key_invalid", ex.Message);
    }

    // DEC-117 corrects DEC-116's original invariant ("a typed number never becomes the key"): under an
    // SMS/Gateway reserve channel, the typed value is the only source the channel has, so a typed and
    // confirmed number becomes exactly the key. The contact type is untouched — same raw value, read
    // independently by each type, no conversion between them (see NoConversionFromContactPhoneNumberExists).
    [Fact]
    public void NationalContactNumber_IsValidAsContact_AndCompletesToTheSameKey()
    {
        Assert.True(PhoneNumber.TryCreate("(050) 123-4567", out var contact));
        Assert.Equal("0501234567", contact.Value);

        Assert.True(AccountPhoneKey.TryCreate(contact.Value, out var key));
        Assert.Equal("+380501234567", key.Value);
    }

    // Control (DEC-117): an explicit '+' is always trusted as already fully international and is never
    // rewritten to Ukrainian, no matter what digits follow it.
    [Fact]
    public void ForeignNumberWithExplicitPlus_IsNeverRewrittenToUkrainian()
    {
        Assert.True(AccountPhoneKey.TryCreate("+48501234567", out var key));
        Assert.Equal("+48501234567", key.Value);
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

    /// #5403 — the set a database query uses to compare CANONICALLY, since it cannot call TryCreate.
    /// The property that matters is not the contents of the list but that every member of it
    /// round-trips: each form must canonicalize back to the key it came from. Asserted that way rather
    /// than against a hand-written expected list, because a hand-written list is a second definition
    /// and would drift from TryCompleteUkrainianMobile exactly as the guard drifted from the data.
    [Theory]
    [InlineData("+380633401101")]
    [InlineData("+380671857885")]
    [InlineData("+380937694539")]
    public void EveryEquivalentStoredForm_CanonicalizesBackToTheSameKey(string canonical)
    {
        var key = AccountPhoneKey.Create(canonical);

        var forms = key.EquivalentStoredForms();

        Assert.Contains(canonical, forms);
        Assert.All(forms, form =>
        {
            Assert.True(AccountPhoneKey.TryCreate(form, out var round), $"'{form}' is not a valid key at all");
            Assert.Equal(key.Value, round.Value);
        });
    }

    /// The local spelling is the whole reason this exists: two production rows were stored that way and
    /// a canonical-only comparison could not see them.
    [Fact]
    public void TheLocalSpelling_IsAmongTheEquivalentForms()
    {
        var key = AccountPhoneKey.Create("+380633401101");

        Assert.Contains("0633401101", key.EquivalentStoredForms());
        Assert.Contains("380633401101", key.EquivalentStoredForms());
        Assert.Contains("633401101", key.EquivalentStoredForms());
    }

    /// A key outside the Ukrainian-mobile shape has exactly ONE form, and the reason is sharper than
    /// "TryCreate refuses to complete it" — which is what this test asserted first, and was wrong.
    ///
    /// The Polish national number 501234567 IS accepted by TryCreate: nine digits starting with '5'
    /// match the Ukrainian mobile SHAPE, so it canonicalizes to +380501234567 — a real Ukrainian
    /// number belonging to somebody else. That is AccountPhoneKey's own named residual gap (#5144),
    /// and it is exactly why a foreign key must offer no national spellings: a guard querying for
    /// "501234567" on behalf of +48501234567 would match a DIFFERENT person's account and refuse
    /// their sign-in, or worse, report them as the holder of a number they have never had.
    [Fact]
    public void AForeignKey_HasOnlyItsOwnCanonicalForm()
    {
        var key = AccountPhoneKey.Create("+48501234567");

        Assert.Equal(["+48501234567"], key.EquivalentStoredForms());

        // The hazard, stated as an assertion rather than as prose: the same digits resolve to a
        // different country's number, so they must never appear in the Polish key's form set.
        Assert.True(AccountPhoneKey.TryCreate("501234567", out var shapeCollision));
        Assert.Equal("+380501234567", shapeCollision.Value);
        Assert.DoesNotContain(shapeCollision.Value, key.EquivalentStoredForms());
    }
}
