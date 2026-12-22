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

    [Fact]
    public void Apply_PutsTheLanguageOnTheInterfaceAndTheDeviceOnDatesAndNumbers()
    {
        var before = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture, CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture);
        try
        {
            var store = new DictionaryStore();
            var culture = new ShellCulture(store);
            culture.Remember("en");
            var device = new CultureInfo("de-DE");

            culture.Apply(device);

            Assert.Equal("en", CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
            Assert.Equal("de-DE", CultureInfo.CurrentCulture.Name);
            Assert.Equal("de-DE", CultureInfo.DefaultThreadCurrentCulture?.Name);
            Assert.Equal("en", CultureInfo.DefaultThreadCurrentUICulture?.TwoLetterISOLanguageName);
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture, CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture) = before;
        }
    }
}
