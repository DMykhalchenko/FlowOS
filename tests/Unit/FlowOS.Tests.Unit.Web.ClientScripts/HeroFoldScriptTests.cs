// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// <summary>Owner 19.11, boards SpacePublicLong / SpacePublicShort — `hero-fold.js` decides how many section keys stay in the column of a public space and when the
/// rest go behind «Ще». Jint runs the SHIPPED file, not a copy. The two boards are the controls: 390×844 draws all six keys, 375×667 the first three and «Ще».</summary>
public sealed class HeroFoldScriptTests
{
    private readonly Engine _js = Load();

    private (int Show, bool Folded) Fit(double foot, double barBottom, double screen, double keyHeight, double gap, int total)
    {
        _js.SetValue("foot", foot);
        _js.SetValue("barBottom", barBottom);
        _js.SetValue("screen", screen);
        _js.SetValue("keyHeight", keyHeight);
        _js.SetValue("gap", gap);
        _js.SetValue("total", total);
        var result = _js.Evaluate("JSON.stringify(flowosHeroFold.fit(foot, barBottom, screen, keyHeight, gap, total))").AsString();
        using var doc = System.Text.Json.JsonDocument.Parse(result);
        return (doc.RootElement.GetProperty("show").GetInt32(), doc.RootElement.GetProperty("folded").GetBoolean());
    }

    [Fact]
    public void TheBoardAt390x844_KeepsAllSixKeys()
        => Assert.Equal((6, false), Fit(foot: 519, barBottom: 60, screen: 844, keyHeight: 48, gap: 10, total: 6));

    [Fact]
    public void SixKeysAt375x667_KeepFourAndFoldTheRest()
        => Assert.Equal((4, true), Fit(foot: 382, barBottom: 60, screen: 667, keyHeight: 48, gap: 10, total: 6));

    // #12673, D52-X75a: the in-app browser the owner reported — without the about paragraph the four keys of a space stand whole.
    [Fact]
    public void TheBoardAt360x588_KeepsAllFourKeys()
        => Assert.Equal((4, false), Fit(foot: 303, barBottom: 56, screen: 588, keyHeight: 48, gap: 10, total: 4));

    [Fact]
    public void ThreeKeysOnAShortScreen_AreNotFolded_BecauseTheyFit()
        => Assert.Equal((3, false), Fit(foot: 382, barBottom: 60, screen: 667, keyHeight: 48, gap: 10, total: 3));

    [Fact]
    public void WhenTheTopBarLeavesLittleRoom_TheColumnFollowsTheRoom()
        => Assert.Equal((1, true), Fit(foot: 300, barBottom: 150, screen: 844, keyHeight: 48, gap: 10, total: 6));

    [Fact]
    public void AColumnNeverFoldsToNothing()
        => Assert.Equal((1, true), Fit(foot: 140, barBottom: 60, screen: 667, keyHeight: 48, gap: 10, total: 5));

    [Theory]
    [InlineData(0, 6)]
    [InlineData(48, 0)]
    public void WhatCannotBeMeasured_IsLeftWhole(double keyHeight, int total)
        => Assert.False(Fit(519, 60, 844, keyHeight, 10, total).Folded);

    // #12673: a page that is never painted (an in-app browser behind its host app) never runs an animation frame; the column must still be measured.
    [Fact]
    public void WhenNoAnimationFrameEverComes_ATimerStillMeasuresTheColumn()
    {
        var engine = new Engine();
        engine.Execute("""
            var measured = 0, timers = [];
            var document = { readyState: 'complete', body: {}, addEventListener: function () {},
                querySelectorAll: function () { measured++; return []; } };
            var requestAnimationFrame = function () { return 1; };
            var setTimeout = function (f) { timers.push(f); return timers.length; };
            var addEventListener = function () {};
            """);
        engine.Execute(File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "js", "hero-fold.js")));
        Assert.Equal(0, engine.Evaluate("measured").AsNumber());

        engine.Execute("timers.forEach(function (f) { f(); }); timers = [];");

        Assert.Equal(1, engine.Evaluate("measured").AsNumber());
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "Web", "FlowOS.Web", "wwwroot", "js", "hero-fold.js")))
            dir = dir.Parent;

        return dir?.FullName ?? throw new FileNotFoundException($"hero-fold.js was not found above {AppContext.BaseDirectory}.");
    }

    private static Engine Load()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/hero-fold.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
            {
                var engine = new Engine();
                engine.Execute(File.ReadAllText(candidate));
                return engine;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"{relative} was not found above {AppContext.BaseDirectory}.");
    }
}
