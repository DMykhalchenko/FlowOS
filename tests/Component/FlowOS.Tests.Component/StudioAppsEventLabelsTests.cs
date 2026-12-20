using System.Globalization;
using System.Resources;
using FlowOS.Web.DeveloperPlatform;
using Xunit;

namespace FlowOS.Tests.Component;

// #13020 — the card of an installed app names each event it did not get; an event with no words would show a type name to a studio owner.
public sealed class StudioAppsEventLabelsTests
{
    private static readonly ResourceManager Admin = new(
        "FlowOS.Web.Resources.Localization.AdminResource", typeof(FlowOS.Web.Localization.AdminResource).Assembly);

    public static TheoryData<string> Events => [.. WebhookEventCatalogue.Events.Select(e => e.Event.Name)];

    [Theory]
    [MemberData(nameof(Events))]
    public void EveryEventAnAppCanBeSent_HasAWordInBothLanguages(string eventName)
    {
        var key = $"Settings.Apps.Event.{eventName}";

        foreach (var culture in new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("uk") })
        {
            var set = Admin.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
            var text = set?.GetString(key);
            Assert.False(string.IsNullOrWhiteSpace(text), $"{key} is missing for '{culture.Name}'");
        }
    }
}
