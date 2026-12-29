// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Web.Errors;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #13687 — the refusal the one who adds somebody else reads, in both languages.
public sealed class SpaceBookingRefusalTests : FlowOSTestContext
{
    [Theory]
    [InlineData("", "Олена is already booked for this class.", "Already booked for this class.")]
    [InlineData("uk", "Олена — уже є запис на це заняття.", "Уже є запис на це заняття.")]
    public void ADuplicate_NamesThePerson_WhenTheNameIsKnown(string culture, string named, string unnamed)
    {
        var words = Services.GetRequiredService<IStringLocalizer<SharedResource>>();
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            Assert.Equal(named, SpaceBookingRefusal.Text(words, DomainErrorCodes.Booking.DuplicateActiveBooking, "Олена"));
            Assert.Equal(unnamed, SpaceBookingRefusal.Text(words, DomainErrorCodes.Booking.DuplicateActiveBooking, " "));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void AnyOtherRefusal_KeepsTheDomainSentence()
    {
        var words = Services.GetRequiredService<IStringLocalizer<SharedResource>>();

        Assert.Equal(
            DomainErrorLocalizer.Localize(DomainErrorCodes.Booking.ClassIsFull),
            SpaceBookingRefusal.Text(words, DomainErrorCodes.Booking.ClassIsFull, "Олена"));
    }
}
