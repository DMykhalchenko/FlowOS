using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #5217 — the bound now has one source (ProfileDisplayName.MaxLength), and every enforcing site derives
// from it. A .resx sentence cannot: it is data, and its number is typed out. So the sentences are pinned
// here instead — widening the column without rewriting them leaves the person reading the OLD number,
// which is worse than a missing sentence because it looks authoritative.
//
// Both cultures, deliberately. `Localizer[key]` resolves against the ambient CurrentUICulture, so a
// test that sets none reads only the neutral .resx — and would stay green while every Ukrainian user
// read the stale number, which is the exact case this file exists to catch.
public sealed class DisplayNameBoundSentencesTests
{
    private static readonly IStringLocalizer<PublicResource> Localizer = BuildLocalizer();

    private static IStringLocalizer<PublicResource> BuildLocalizer()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddFlowOsLocalization();
        return services.BuildServiceProvider().GetRequiredService<IStringLocalizer<PublicResource>>();
    }

    [Theory]
    [InlineData("SignIn.Error.DisplayNameTooLong", "en")]
    [InlineData("SignIn.Error.DisplayNameTooLong", "uk-UA")]
    [InlineData("SecuritySettings.Status.DisplayNameTooLong", "en")]
    [InlineData("SecuritySettings.Status.DisplayNameTooLong", "uk-UA")]
    public void TheRefusalSentence_NamesTheBoundTheAggregateActuallyEnforces(string key, string culture)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);

            var sentence = Localizer[key];

            Assert.False(sentence.ResourceNotFound, $"{key} has no sentence in {culture}.");
            Assert.Contains(
                ProfileDisplayName.MaxLength.ToString(CultureInfo.InvariantCulture),
                sentence.Value,
                StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }
}
