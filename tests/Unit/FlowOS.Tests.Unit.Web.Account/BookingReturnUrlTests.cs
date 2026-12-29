using FlowOS.Web.Account;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #5448 — the parser that decides whether the sign-in door may say what the visitor came to do. A
// returnUrl is attacker-composable (it is whatever was in the link they clicked), so the rejections below
// are the load-bearing half: every one of them is a shape that a plain "does it start with /s/" check
// accepts, and each is paired with the accepted form it imitates so a parser that said no to everything
// could not pass this suite either.
public sealed class BookingReturnUrlTests
{
    private static readonly Guid Slot = Guid.Parse("11111111-2222-3333-4444-555555555555");

    [Fact]
    public void TheBookingRouteParsesToItsSlugAndSlot()
    {
        Assert.True(BookingReturnUrl.TryParseBooking($"/s/prana-lviv/book/{Slot}", out var slug, out var slotId));
        Assert.Equal("prana-lviv", slug);
        Assert.Equal(Slot, slotId);
    }

    [Theory]
    // Nothing to say anything about.
    [InlineData(null)]
    [InlineData("")]
    // Another route entirely — the door renders as it always has.
    [InlineData("/me/feed")]
    [InlineData("/s/prana-lviv/classes")]
    // The price of a plan is another address with its own sentence (TryParsePlan).
    [InlineData("/s/prana-lviv/buy/11111111-2222-3333-4444-555555555555")]
    // Protocol-relative and backslash forms: a browser reads both as ANOTHER ORIGIN, and both survive a
    // naive "starts with /" test. This is the open-redirect shape, refused before anything is looked up.
    [InlineData("//evil.example/s/prana-lviv/book/11111111-2222-3333-4444-555555555555")]
    [InlineData("/\\evil.example/s/prana-lviv/book/11111111-2222-3333-4444-555555555555")]
    [InlineData("https://evil.example/s/prana-lviv/book/11111111-2222-3333-4444-555555555555")]
    // A query or a fragment makes this a different address than the shape above describes.
    [InlineData("/s/prana-lviv/book/11111111-2222-3333-4444-555555555555?next=/admin")]
    [InlineData("/s/prana-lviv/book/11111111-2222-3333-4444-555555555555#x")]
    // Extra segments on either side of the id.
    [InlineData("/s/prana/lviv/book/11111111-2222-3333-4444-555555555555")]
    [InlineData("/s/prana-lviv/book/11111111-2222-3333-4444-555555555555/pay")]
    // An empty slug, and an id that is not one.
    [InlineData("/s//book/11111111-2222-3333-4444-555555555555")]
    [InlineData("/s/prana-lviv/book/not-a-guid")]
    // A control character in the path: the injection shape CultureEndpoints.ResolveReturnUrl already refuses.
    [InlineData("/s/prana-lviv\n/book/11111111-2222-3333-4444-555555555555")]
    public void EverythingElseIsRefused(string? returnUrl)
    {
        Assert.False(BookingReturnUrl.TryParseBooking(returnUrl, out var slug, out var slotId));
        Assert.Null(slug);
        Assert.Equal(Guid.Empty, slotId);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("?gift=1", true)]
    public void ThePlanRouteParsesToItsSlugPlanAndGift(string query, bool gift)
    {
        Assert.True(BookingReturnUrl.TryParsePlan($"/s/prana-lviv/buy/{Slot}{query}", out var slug, out var planId, out var asGift));
        Assert.Equal("prana-lviv", slug);
        Assert.Equal(Slot, planId);
        Assert.Equal(gift, asGift);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("?gift=1")]
    [InlineData("/s/prana-lviv/book/11111111-2222-3333-4444-555555555555")]
    [InlineData("/s/prana-lviv/buy/11111111-2222-3333-4444-555555555555?gift=2")]
    [InlineData("/s/prana-lviv/buy/11111111-2222-3333-4444-555555555555?next=/admin&gift=1")]
    [InlineData("//evil.example/s/prana-lviv/buy/11111111-2222-3333-4444-555555555555?gift=1")]
    public void AnotherAddressIsNotAPlan(string? returnUrl)
    {
        Assert.False(BookingReturnUrl.TryParsePlan(returnUrl, out var slug, out var planId, out _));
        Assert.Null(slug);
        Assert.Equal(Guid.Empty, planId);
    }
}
