// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.App.PlatformServices;
using Xunit;

namespace FlowOS.Tests.Unit.App;

public sealed class ShellCultureTests
{
    [Fact]
    public void WithNoChoice_TheLanguageIsUkrainian()
    {
        Assert.Equal("uk", new ShellCulture(new DictionaryStore()).Language);
    }

    [Fact]
    public void ARememberedLanguage_IsTheOneInForceAfterARestart()
    {
        var store = new DictionaryStore();

        Assert.True(new ShellCulture(store).Remember("en"));

        Assert.Equal("en", new ShellCulture(store).Language);
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("")]
    [InlineData("EN")]
    [InlineData("uk-UA")]
    public void ALanguageTheResourcesCannotAnswerIn_IsNeitherKeptNorUsed(string choice)
    {
        var store = new DictionaryStore();
        var culture = new ShellCulture(store);

        Assert.False(culture.Remember(choice));

        Assert.Null(store.Get("flowos.culture"));
        Assert.Equal("uk", culture.Language);
    }

    [Fact]
    public void AValueThatIsNotALanguageInTheStore_ReadsAsTheDefault()
    {
        var store = new DictionaryStore();
        store.Set("flowos.culture", "klingon");

        Assert.Equal("uk", new ShellCulture(store).Language);
    }

    // #13927 — a phone in another language must not name the days of the page; one in the same language keeps the format of its region.
    [Theory]
    [InlineData("uk", "ru-RU", "uk")]
    [InlineData("uk", "uk-UA", "uk-UA")]
    [InlineData("en", "de-DE", "en")]
    [InlineData("en", "en-GB", "en-GB")]
    public void Dates_AreInTheLanguageOfTheInterface(string language, string device, string formats) => Restoring(() =>
    {
        var culture = new ShellCulture(new DictionaryStore());
        culture.Remember(language);

        culture.Start(new CultureInfo(device));

        AssertInForce(language, formats);
    });

    // The device is the one of the start: after the first language replaced the culture of the thread, the switch still knows the phone's region.
    [Fact]
    public void ALanguageChosenLater_TakesTheDatesWithIt_AndTheRegionOfTheDevice() => Restoring(() =>
    {
        var culture = new ShellCulture(new DictionaryStore());
        culture.Start(new CultureInfo("en-GB"));
        AssertInForce("uk", "uk");

        culture.Remember("en");
        culture.Apply();

        AssertInForce("en", "en-GB");
    });

    private static void AssertInForce(string language, string formats)
    {
        Assert.Equal((language, language), (CultureInfo.CurrentUICulture.Name, CultureInfo.DefaultThreadCurrentUICulture?.Name));
        Assert.Equal((formats, formats), (CultureInfo.CurrentCulture.Name, CultureInfo.DefaultThreadCurrentCulture?.Name));
    }

    private static void Restoring(Action test)
    {
        var before = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture, CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture);
        try
        {
            test();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture, CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture) = before;
        }
    }
}
