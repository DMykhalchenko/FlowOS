// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

// #5119 — `Client.Phone` is a CONTACT value, so one phone lives in the table as any of `0671234567`,
// `380671234567` or `+380671234567` depending on when and how the row was written. An exact-match lookup
// therefore answered "no such client" for a person plainly present, and the answer depended on which of
// the equivalent shapes each side happened to hold — nothing about it looked wrong from either end.
//
// Every case below is stated as a RELATION between two shapes rather than as a literal expected list:
// the claim is "these two strings denote the same phone", and a test that pinned the exact set would
// pass just as well if the set were right for the wrong reason.
public sealed class PhoneMatchFormsTests
{
    // The three shapes one Ukrainian number is actually stored in, in every direction. This is the
    // defect: whichever one the caller holds, it must find whichever one the row holds.
    [Theory]
    [InlineData("+380671234567", "0671234567")]
    [InlineData("+380671234567", "380671234567")]
    [InlineData("0671234567", "+380671234567")]
    [InlineData("380671234567", "+380671234567")]
    [InlineData("0671234567", "380671234567")]
    [InlineData("067 123 45 67", "+380671234567")]
    public void EquivalentShapes_FindEachOther(string lookedUpWith, string storedAs)
    {
        Assert.Contains(storedAs, PhoneMatchForms.For(lookedUpWith));
    }

    // THE CONTROL, and without it the theory above proves nothing: a different number must NOT be in the
    // set. A `For` that returned every plausible string would satisfy every case above.
    [Theory]
    [InlineData("+380671234567", "0671234568")]
    [InlineData("+380671234567", "+380671234568")]
    [InlineData("+380671234567", "+48501234567")]
    [InlineData("0671234567", "0501234567")]
    public void ADifferentNumber_IsNeverInTheSet(string lookedUpWith, string other)
    {
        Assert.DoesNotContain(other, PhoneMatchForms.For(lookedUpWith));
    }

    // A number this project cannot canonicalize gets exactly one form — itself. Matching stays as narrow
    // as it is today rather than guessing a country, which is what `AccountPhoneKey` refuses to do and
    // what an ambiguous CRM match cannot afford.
    [Fact]
    public void AForeignNationalNumber_IsNotWidened()
    {
        var forms = PhoneMatchForms.For("48501234567");

        Assert.Equal(["48501234567"], forms);
    }

    // A foreign number WITH its country code is canonical already; it gains the plus-less shape and
    // nothing else. In particular it must not gain a `0`-prefixed "national" form — the trunk prefix of
    // a country whose completion rules this project does not implement is not knowable.
    [Fact]
    public void AForeignInternationalNumber_GainsNoInventedNationalForm()
    {
        var forms = PhoneMatchForms.For("+48501234567");

        Assert.Contains("+48501234567", forms);
        Assert.Contains("48501234567", forms);
        Assert.DoesNotContain("0501234567", forms);
    }

    // Not a phone number at all → an empty set, so the caller's `IN ()` matches nothing. Returning the
    // input unchanged instead would let unrelated text look up a row (#5142's shape, one layer over).
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-phone")]
    [InlineData("1234567")]
    public void SomethingThatIsNotAPhoneNumber_YieldsNoFormsAtAll(string? raw)
    {
        Assert.Empty(PhoneMatchForms.For(raw));
    }

    // The set never loses what exact matching already found — this change may only widen, never narrow,
    // or fixing the lookup would break the rows it already served.
    [Theory]
    [InlineData("+380671234567")]
    [InlineData("380671234567")]
    [InlineData("0671234567")]
    [InlineData("+48501234567")]
    [InlineData("48501234567")]
    public void TheInputItself_IsAlwaysAmongTheForms(string raw)
    {
        Assert.Contains(raw, PhoneMatchForms.For(raw));
    }
}
