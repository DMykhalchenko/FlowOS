using System.Globalization;
using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #4936 / DEC-105/DEC-110 — a guest teacher's row appends "· гість" to the eyebrow so a studio's own
// audience can tell it is hosting this person, not employing them. IsGuestInstructor defaults false
// (IEventFeedItem), so every projection other than the one populating it stays byte-identical.
public sealed class FlowCardGuestInstructorTests : FlowOSTestContext
{
    [Fact]
    public void GuestInstructor_EyebrowAppendsGuestLabel()
    {
        // Pin the culture rather than assert against the process's ambient one (#3426 — matches this
        // file's siblings): the label is looked up via IStringLocalizer, whose resolved value depends
        // on CurrentUICulture.
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            var item = new DiscoverySlotFeedItemDto(
                Guid.NewGuid(), "Ранкова Хатха", DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(3),
                "Простір Ко", "prostir-ko", "Соломія Гнатюк", 16, "fire", null, "зал А", IsGuest: true);

            var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

            Assert.Contains("гість", cut.Find(".fc-studio").TextContent);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public void ResidentInstructor_EyebrowCarriesNoGuestLabel()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            var item = new DiscoverySlotFeedItemDto(
                Guid.NewGuid(), "Ранкова Хатха", DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(3),
                "Простір Ко", "prostir-ko", "Марія Лозова", 16, "wood", null, "зал А", IsGuest: false);

            var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

            Assert.DoesNotContain("гість", cut.Find(".fc-studio").TextContent);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }
}
