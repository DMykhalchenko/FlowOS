using System.Globalization;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #3881 — the visitor-facing half of the demo-tenant refusal. A resource key that does not resolve is not
// a build error and not an exception: `IStringLocalizer` hands back the KEY, so a typo here ships as
// «Booking.Error.PaymentDemoTenant» rendered to a student on a public page. The two message keys are the
// entire user-visible outcome of this fix, so they are checked in both cultures against the real resource
// manager — with a control that the check can fail (a key nobody defined must report ResourceNotFound).
public class DemoTenantPaymentCopyTests
{
    [Theory]
    [InlineData("en", "Booking.Error.PaymentDemoTenant")]
    [InlineData("en", "Detail.PayDemoTenant")]
    [InlineData("uk", "Booking.Error.PaymentDemoTenant")]
    [InlineData("uk", "Detail.PayDemoTenant")]
    public void TheDemoRefusalCopy_Resolves_InBothCultures(string culture, string key)
    {
        var value = Localized(culture, key);

        Assert.False(value.ResourceNotFound);
        Assert.NotEqual(key, value.Value);
        // Not "unavailable right now": the point of the separate key is that nothing here will change.
        Assert.Contains(culture == "uk" ? "демонстраційний" : "demo", value.Value, StringComparison.OrdinalIgnoreCase);
    }

    // The refusal that arrives AFTER the seat is reserved says a different thing, and says the booking
    // first: shown alone, "online payment is unavailable" reads as "you are not booked" to someone looking
    // for exactly that answer, and the retry it invites is refused as a duplicate.
    [Theory]
    [InlineData("en", "Booking.PayRefused.DemoTenant")]
    [InlineData("en", "Booking.PayRefused.PayAtStudio")]
    [InlineData("uk", "Booking.PayRefused.DemoTenant")]
    [InlineData("uk", "Booking.PayRefused.PayAtStudio")]
    public void ThePostBookingRefusalCopy_AffirmsTheBooking_InBothCultures(string culture, string key)
    {
        var value = Localized(culture, key);

        Assert.False(value.ResourceNotFound);
        Assert.Contains(culture == "uk" ? "записано" : "booked", value.Value, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheCheckCanFail()
        => Assert.True(Localized("uk", "Booking.Error.NoSuchKeyExists").ResourceNotFound);

    private static LocalizedString Localized(string culture, string key)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var factory = new ResourceManagerStringLocalizerFactory(
                Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
                NullLoggerFactory.Instance);
            return new StringLocalizer<PublicResource>(factory)[key];
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
