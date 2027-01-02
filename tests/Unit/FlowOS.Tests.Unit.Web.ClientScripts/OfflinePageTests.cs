// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #11319 / ADR-0031 (board OfflineSnapshot, D52-X19): the SHIPPED offline.js under Jint — what the block «Ваш розклад · Збережено <коли>» says, as a pure function of the snapshot,
/// the time and the language. Times are built from the device's own clock (the page has no network to learn the studio's zone), so these tests hold in any zone.
/// Not covered: the DOM drawing, the language cookie and the reload on `online` (a browser), and the page with the snapshot script absent — the live pass.
public sealed class OfflinePageTests
{
    private const string Prelude = """
        function iso(y, m, d, h, mi) { return new Date(y, m, d, h, mi).toISOString(); }
        var NOW = new Date(2026, 9, 12, 9, 0).getTime();
        function entry(day, h, mi, extra) {
            var e = { title: 'Mat Pilates', startUtc: iso(2026, 9, day, h, mi), endUtc: iso(2026, 9, day, h + 1, mi), place: 'вул. Хрещатик 22', format: 'in-person',
                      status: 'Confirmed', organizer: 'Катерина Л.', tenantId: 't1' };
            for (var k in (extra || {})) e[k] = extra[k];
            return e;
        }
        function snap(entries, writtenAt) { return { actorId: 'A', writtenAt: writtenAt === undefined ? NOW : writtenAt, expiresAt: NOW + 7 * 86400000, entries: entries }; }
        """;

    [Fact]
    public void RowsAreGroupedByDay_TodayAndTomorrowByName_OtherDaysByWeekday()
    {
        var js = Load();
        js.Execute("var m = flowosOfflinePage.buildModel(snap([entry(12, 19, 0), entry(12, 20, 30), entry(13, 10, 0), entry(14, 18, 30)]), NOW, 'uk');");

        Assert.Equal(3, js.Evaluate("m.groups.length").AsNumber());
        Assert.Equal("Сьогодні", js.Evaluate("m.groups[0].label").AsString());
        Assert.Equal("пн, 12 жовтня", js.Evaluate("m.groups[0].date").AsString());
        Assert.Equal(2, js.Evaluate("m.groups[0].rows.length").AsNumber());
        Assert.Equal("Завтра", js.Evaluate("m.groups[1].label").AsString());
        Assert.Equal("вт, 13 жовтня", js.Evaluate("m.groups[1].date").AsString());
        Assert.Equal("Середа", js.Evaluate("m.groups[2].label").AsString());
        Assert.Equal("14 жовтня", js.Evaluate("m.groups[2].date").AsString());
        Assert.Equal("19:00", js.Evaluate("m.groups[0].rows[0].time").AsString());
    }

    [Fact]
    public void ARow_SaysTheOrganiserAndThePlace_OrOnline_AndTheStatusInWords()
    {
        var js = Load();
        js.Execute("var m = flowosOfflinePage.buildModel(snap([entry(12, 19, 0), entry(13, 10, 0, { format: 'online', place: '' })]), NOW, 'uk');");

        Assert.Equal("Катерина Л. · вул. Хрещатик 22", js.Evaluate("m.groups[0].rows[0].sub").AsString());
        Assert.Equal("Катерина Л. · онлайн", js.Evaluate("m.groups[1].rows[0].sub").AsString());
        Assert.Equal("записано", js.Evaluate("m.groups[0].rows[0].status").AsString());
    }

    [Theory]
    [InlineData("NOW", "Збережено сьогодні, 09:00")]
    [InlineData("new Date(2026, 9, 11, 21, 40).getTime()", "Збережено вчора, 21:40")]
    [InlineData("new Date(2026, 9, 8, 7, 5).getTime()", "Збережено 8 жовтня, 07:05")]
    public void TheBand_SaysWhenTheSnapshotWasWritten_SoTheAgeIsNeverHidden(string writtenAt, string expected)
    {
        var js = Load();
        js.Execute($"var m = flowosOfflinePage.buildModel(snap([entry(12, 19, 0)], {writtenAt}), NOW, 'uk');");

        Assert.Equal(expected, js.Evaluate("m.when").AsString());
    }

    [Fact]
    public void English_UsesEnglishWordsForTheSameFacts()
    {
        var js = Load();
        js.Execute("var m = flowosOfflinePage.buildModel(snap([entry(12, 19, 0), entry(13, 10, 0, { format: 'online' })]), NOW, 'en');");

        Assert.Equal("Today", js.Evaluate("m.groups[0].label").AsString());
        Assert.Equal("Mon, 12 October", js.Evaluate("m.groups[0].date").AsString());
        Assert.Equal("Saved today, 09:00", js.Evaluate("m.when").AsString());
        Assert.Equal("Katerina · online".Replace("Katerina", "Катерина Л."), js.Evaluate("m.groups[1].rows[0].sub").AsString());
        Assert.Equal("booked", js.Evaluate("m.groups[0].rows[0].status").AsString());
    }

    [Fact]
    public void AClassThatHasStarted_IsNotListed_AndNothingListedMeansNoGroups()
    {
        var js = Load();
        js.Execute("var m = flowosOfflinePage.buildModel(snap([entry(12, 8, 0), entry(11, 19, 0)]), NOW, 'uk');");

        Assert.Equal(0, js.Evaluate("m.groups.length").AsNumber());
    }

    [Fact]
    public void ANullSnapshot_IsAnEmptyModel_NotAnError()
    {
        var js = Load();
        js.Execute("var m = flowosOfflinePage.buildModel(null, NOW, 'uk');");

        Assert.Equal(0, js.Evaluate("m.groups.length").AsNumber());
        Assert.Equal(string.Empty, js.Evaluate("m.when").AsString());
    }

    [Fact]
    public void AnEntryWithAnUnreadableDate_IsDropped_AndTheRestStillDraw()
    {
        var js = Load();
        js.Execute("var m = flowosOfflinePage.buildModel(snap([entry(12, 19, 0, { startUtc: 'soon' }), entry(13, 10, 0)]), NOW, 'uk');");

        Assert.Equal(1, js.Evaluate("m.groups.length").AsNumber());
        Assert.Equal("Завтра", js.Evaluate("m.groups[0].label").AsString());
    }

    // #14130 — the app loads the same file beside its own page: it gives the words and touches nothing.
    [Fact]
    public void InTheApp_TheFileLeavesThePageAlone_AndGivesTheWords_OrNothing()
    {
        var engine = new Engine();
        engine.Execute(Prelude + "var touched = 0; var window = { addEventListener: function () { touched++; } }; var document = { cookie: '', querySelector: function () { return null; } };"
            + "window.document = document;" + ReadShipped() + "function at(day) { window.flowosOfflineSnapshot = { read: function () { return Promise.resolve(day ? snap([entry(12, 19, 0, { startUtc: new Date(Date.now() + day * 86400000).toISOString() })]) : null); } }; }");
        Assert.Equal(0, engine.Evaluate("touched").AsNumber());

        engine.Execute("var out; at(3); window.flowosOfflinePage.saved('uk').then(function (m) { out = m; });");
        engine.Advanced.ProcessTasks();
        Assert.Equal("Mat Pilates", engine.Evaluate("out.groups[0].rows[0].title").AsString());

        foreach (var nothing in new[] { "at(0)", "at(-1)", "delete window.flowosOfflineSnapshot" })
        {
            engine.Execute($"out = 'unset'; {nothing}; window.flowosOfflinePage.saved('uk').then(function (m) {{ out = m; }});");
            engine.Advanced.ProcessTasks();
            Assert.True(engine.Evaluate("out === null").AsBoolean(), nothing);
        }
    }

    private static Engine Load()
    {
        var engine = new Engine();
        engine.Execute(Prelude + ReadShipped());
        return engine;
    }

    private static string ReadShipped()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/offline.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var path = Path.Combine(dir.FullName, relative);
            if (File.Exists(path))
                return File.ReadAllText(path);
            dir = dir.Parent;
        }

        throw new FileNotFoundException(relative);
    }
}
