// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using Xunit;

namespace FlowOS.Tests.Unit.App;

public sealed class ShellThemeChoiceTests
{
    [Theory]
    [InlineData("dark", "light")]
    [InlineData("light", "dark")]
    public void AThemeUnlikeTheSystems_IsKeptOverARestart(string chosen, string system)
    {
        var store = new DictionaryStore();

        new ShellThemeChoice(store).Choose(chosen, system);

        Assert.Equal(chosen, new ShellThemeChoice(store).Chosen);
    }

    [Fact]
    public void TheSystemsOwnTheme_GoesBackToFollowingTheSystem()
    {
        var choice = new ShellThemeChoice(new DictionaryStore());
        choice.Choose("dark", system: "light");

        choice.Choose("light", system: "light");

        Assert.Null(choice.Chosen);
    }

    [Fact]
    public void AnUnknownTheme_ChangesNothing_AndOneInTheStoreIsNoChoice()
    {
        var store = new DictionaryStore();
        var choice = new ShellThemeChoice(store);
        choice.Choose("dark", system: "light");

        choice.Choose("sepia", system: "light");
        Assert.Equal("dark", choice.Chosen);

        store.Set("flowos.theme", "sepia");
        Assert.Null(choice.Chosen);
    }
}
