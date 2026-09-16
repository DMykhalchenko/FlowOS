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
}
