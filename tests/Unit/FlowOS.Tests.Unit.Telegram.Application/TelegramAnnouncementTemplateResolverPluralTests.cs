// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

// #5738 — the series-announcement template used the genitive-plural noun ("занять") for every count,
// including 1 and 2, which need the Slavic "One"/"Few" form ("заняття") instead.
public class TelegramAnnouncementTemplateResolverPluralTests
{
    private readonly TelegramAnnouncementTemplateResolver _resolver = new();

    [Theory]
    [InlineData(1, "1 заняття")]
    [InlineData(2, "2 заняття")]
    [InlineData(4, "4 заняття")]
    [InlineData(5, "5 занять")]
    [InlineData(11, "11 занять")]
    [InlineData(21, "21 заняття")]
    public void Resolve_UkrainianSeriesAnnouncement_UsesTheCorrectPluralForm(int count, string expectedPhrase)
    {
        var parameters = new Dictionary<string, string>
        {
            ["ClassName"] = "Йога",
            ["Count"] = count.ToString(),
            ["When"] = "10 вересня",
        };

        var text = _resolver.Resolve(TelegramAnnouncementTemplateKey.SeriesScheduled, "uk", parameters);

        Assert.Contains(expectedPhrase, text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "1 class")]
    [InlineData(2, "2 classes")]
    public void Resolve_EnglishSeriesAnnouncement_UsesTheCorrectSingularOrPlural(int count, string expectedPhrase)
    {
        var parameters = new Dictionary<string, string>
        {
            ["ClassName"] = "Yoga",
            ["Count"] = count.ToString(),
            ["When"] = "September 10",
        };

        var text = _resolver.Resolve(TelegramAnnouncementTemplateKey.SeriesScheduled, "en", parameters);

        Assert.Contains(expectedPhrase, text, StringComparison.Ordinal);
    }

    // #6978 / DEC-163 rule 4 — an announcement about an online class says so, in the group's language, and
    // an in-person one is untouched.
    [Theory]
    [InlineData("en", "Yoga on 10 September · online.")]
    [InlineData("uk", "Йога, 10 вересня · онлайн.")]
    public void Resolve_OnlineClassAnnouncement_AppendsTheLocalizedWordToTheTime(string locale, string expectedTail)
    {
        var (name, when) = locale == "en" ? ("Yoga", "10 September") : ("Йога", "10 вересня");
        var parameters = new Dictionary<string, string> { ["ClassName"] = name, ["When"] = when, ["Online"] = "1" };

        var text = _resolver.Resolve(TelegramAnnouncementTemplateKey.ClassScheduled, locale, parameters);

        Assert.EndsWith(expectedTail, text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(TelegramAnnouncementTemplateKey.ClassScheduled)]
    [InlineData(TelegramAnnouncementTemplateKey.SeriesScheduled)]
    public void Resolve_InPersonAnnouncement_NeverMentionsOnline(TelegramAnnouncementTemplateKey key)
    {
        var parameters = new Dictionary<string, string> { ["ClassName"] = "Yoga", ["When"] = "10 September", ["Count"] = "3" };

        var text = _resolver.Resolve(key, "en", parameters);

        Assert.DoesNotContain("online", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Resolve_OnlineSeriesAnnouncement_AppendsTheWordAfterTheFirstOccurrenceTime()
    {
        var parameters = new Dictionary<string, string> { ["ClassName"] = "Yoga", ["When"] = "10 September", ["Count"] = "3", ["Online"] = "1" };

        var text = _resolver.Resolve(TelegramAnnouncementTemplateKey.SeriesScheduled, "en", parameters);

        Assert.Contains("starting 10 September · online.", text, StringComparison.Ordinal);
    }
}
