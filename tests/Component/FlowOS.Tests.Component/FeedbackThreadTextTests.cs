// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Web.Localization;
using FlowOS.Web.Public;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X28 (DEC-425) — what a signed-in person's report looks like as the first message of their conversation «Підтримка FlowOS» (board ChatSupport):
// «Помилка · {their words} Екран: {screen}». A thread message holds 2000 characters, so a longer report is cut with an ellipsis; the submission keeps every word.
public sealed class FeedbackThreadTextTests
{
    private static IStringLocalizer<SharedResource> Localizer() =>
        new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance));

    [Fact]
    public void TheTypeThePersonsWordsAndTheScreen_AreOneLine()
    {
        var text = FeedbackEndpoints.ThreadText(Localizer(), FeedbackKind.Bug, "Paid for the class, no booking", "Class payment");

        Assert.Equal("Bug · Paid for the class, no booking Screen: Class payment", text);
    }

    [Theory]
    [InlineData(FeedbackKind.Complaint, "Complaint")]
    [InlineData(FeedbackKind.Idea, "Idea")]
    [InlineData(FeedbackKind.Unspecified, "Bug")]
    public void EachTypeHasItsWord_AndAReportWithNoScreenHasNoScreenSentence(FeedbackKind kind, string word)
    {
        var text = FeedbackEndpoints.ThreadText(Localizer(), kind, "Words", null);

        Assert.Equal($"{word} · Words", text);
    }

    [Fact]
    public void ALongReport_IsCutWithAnEllipsis_BelowTheMessageLimit()
    {
        var text = FeedbackEndpoints.ThreadText(Localizer(), FeedbackKind.Bug, new string('я', 4000), "Screen");

        Assert.EndsWith("…", text, StringComparison.Ordinal);
        Assert.True(text.Length <= 1900, $"{text.Length} characters");
        Assert.StartsWith("Bug · яяя", text, StringComparison.Ordinal);
    }
}
