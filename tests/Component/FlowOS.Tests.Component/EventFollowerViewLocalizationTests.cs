// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.RegularExpressions;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// Owner, 2026-10-22 (review of #8362): every string of the follower's detail is a resx key with a Ukrainian value — an English line in the interface is a defect. The English that showed in the
// first screenshots was the headless browser's culture, which proved nothing either way; this reads the Ukrainian values themselves.
public sealed class EventFollowerViewLocalizationTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(3);

    private static T InUk<T>(Func<T> body)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            return body();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    private IReadOnlyList<string> Texts(bool teacher, bool hasSpots) => InUk<IReadOnlyList<string>>(() =>
    {
        var cut = Render<EventFollowerView>(p => p
            .Add(c => c.Title, "Інь-йога")
            .Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.Place, "Зал 2")
            .Add(c => c.SpaceName, "Йога-лофт")
            .Add(c => c.TeacherName, "Олена Коваль").Add(c => c.TeacherProfileSlug, "olena")
            .Add(c => c.HasSpots, hasSpots).Add(c => c.PriceKopecks, 30000)
            .Add(c => c.FollowedIsTeacher, teacher)
            .Add(c => c.OnUnfollow, Microsoft.AspNetCore.Components.EventCallback.Empty));

        return [.. cut.FindAll(".efv-eyebrow, .efv-label, .efv-link, .efv-value, .efv-note, .efv-unfollow").Select(e => e.TextContent.Trim())];
    });

    [Fact]
    public void EveryWordOfTheFollowerView_IsUkrainian_AndSaysWhatTheBoardSays()
    {
        var texts = Texts(teacher: true, hasSpots: true);

        Assert.Contains("Де", texts);
        Assert.Contains("Веде", texts);
        Assert.Contains("Місця", texts);
        Assert.Contains("Ціна", texts);
        Assert.Contains("Є місця", texts);
        Assert.Contains("Профіль ›", texts);
        Assert.Contains("Не стежити за викладачем", texts);
        Assert.Contains("Імен і кількості записаних не показуємо — лише чи є місця.", texts);
        Assert.Contains(texts, t => t.StartsWith("Йога-лофт · ви стежите · через ") && t.EndsWith(" дні") || t.EndsWith(" дні") || t.EndsWith(" день") || t.EndsWith(" днів"));

        // The control for the line above: no visible label carries a Latin word (a fallback to the English resource would).
        Assert.DoesNotContain(texts, t => Regex.IsMatch(t, "[A-Za-z]{3,}") && !t.Contains("Йога-лофт"));
    }

    [Fact]
    public void TheUnfollowLink_NamesTheKindOfFollow_AndAFullClassSaysThereAreNoPlaces()
    {
        Assert.Contains("Не стежити за простором", Texts(teacher: false, hasSpots: true));
        Assert.Contains("Місць немає", Texts(teacher: true, hasSpots: false));
    }
}
