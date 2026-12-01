// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// ADR-0031 / #11319 — the SHIPPED offline-snapshot.js under Jint with an in-memory backend that has the same contract as the IndexedDB one
/// (getAll / one atomic apply / clear). One test per rule of the ADR: what is never written, the term and the session bound, each cleaning
/// event, the actor mismatch, a snapshot whose `lastActor` record is missing, several tabs.
/// Not covered: a real browser's IndexedDB (transactions, a blocked upgrade, private mode) and the worker's own deletion on CLEAR_CACHES — the live pass.
public sealed class OfflineSnapshotTests
{
    private const string Stub = """
        var store = {};
        var backend = {
            getAll: function () { return Promise.resolve(JSON.parse(JSON.stringify(store))); },
            apply: function (deletes, puts) {
                deletes.forEach(function (k) { delete store[k]; });
                Object.keys(puts).forEach(function (k) { store[k] = JSON.parse(JSON.stringify(puts[k])); });
                return Promise.resolve(true);
            },
            clear: function () { store = {}; return Promise.resolve(true); }
        };
        var location = { search: '' };
        var NOW = Date.UTC(2026, 10, 24, 9, 0, 0);
        var HOUR = 3600000, DAY = 24 * HOUR;
        function iso(ms) { return new Date(ms).toISOString(); }
        function entry(offsetMs, extra) {
            var e = { title: 'Mat Pilates', startUtc: iso(NOW + offsetMs), endUtc: iso(NOW + offsetMs + HOUR), place: 'вул. Хрещатик 22', format: 'in-person',
                      status: 'Confirmed', organizer: 'Катерина Л.', tenantId: 't1' };
            for (var k in (extra || {})) e[k] = extra[k];
            return e;
        }
        var sessionEnd = iso(NOW + 30 * DAY);
        var out;
        function run(promise) { out = undefined; promise.then(function (v) { out = v; }); }
        """;

    private const string Wire = "flowosOfflineSnapshot.useBackend(backend); flowosOfflineSnapshot.useClock(function () { return NOW; });";

    [Fact]
    public void NothingIsWritten_WhileTheSwitchIsOff()
    {
        var js = Load();
        Assert.False(Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR)], sessionEnd)").AsBoolean());
        Assert.Equal(0, js.Evaluate("Object.keys(store).length").AsNumber());
    }

    [Fact]
    public void TheSwitchOfOneActor_IsNotTheSwitchOfAnother()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Assert.True(Await(js, "flowosOfflineSnapshot.isEnabled('A')").AsBoolean());
        Assert.False(Await(js, "flowosOfflineSnapshot.isEnabled('B')").AsBoolean());
        Assert.False(Await(js, "flowosOfflineSnapshot.write('B', 's', [entry(HOUR)], sessionEnd)").AsBoolean());
    }

    [Fact]
    public void OnlyTheWhitelistedFields_AreStored_NothingAboutMoneyContactsOrJoinLinks()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR, { priceKopecks: '45000', studentEmail: 'x@example.com', joinUrl: 'https://meet.example/abc', note: 'private', phone: '+380' })], sessionEnd)");
        var stored = Await(js, "flowosOfflineSnapshot.read()");
        Assert.False(stored.IsNull());
        var json = js.Evaluate("JSON.stringify(out)").AsString();
        foreach (var banned in new[] { "priceKopecks", "studentEmail", "joinUrl", "note", "phone", "x@example.com", "meet.example" })
            Assert.DoesNotContain(banned, json);
        Assert.Contains("Mat Pilates", json);
    }

    [Fact]
    public void TheTerm_IsSevenDays_WhenTheSessionOutlivesIt()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR)], sessionEnd)");
        Assert.Equal(7 * 24 * 3600000.0, js.Evaluate("store['snapshot:A'].expiresAt - store['snapshot:A'].writtenAt").AsNumber());
    }

    [Fact]
    public void TheSessionBound_WinsOverTheTerm_WhenItEndsSooner()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR)], iso(NOW + 2 * DAY))");
        Assert.Equal(2 * 24 * 3600000.0, js.Evaluate("store['snapshot:A'].expiresAt - NOW").AsNumber());
    }

    [Theory]
    [InlineData("undefined")]
    [InlineData("'not a date'")]
    [InlineData("iso(NOW - HOUR)")]
    public void NoUsableSessionEnd_WritesNothing(string sessionEndExpression)
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Assert.False(Await(js, $"flowosOfflineSnapshot.write('A', 's', [entry(HOUR)], {sessionEndExpression})").AsBoolean());
        Assert.Equal(0, js.Evaluate("Object.keys(store).filter(function (k) { return k.indexOf('snapshot:') === 0; }).length").AsNumber());
    }

    [Fact]
    public void ASnapshotPastItsTerm_IsDeletedNotDrawn()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR)], sessionEnd)");
        js.Execute("flowosOfflineSnapshot.useClock(function () { return NOW + 7 * DAY + 1; });");
        Assert.True(Await(js, "flowosOfflineSnapshot.read()").IsNull());
        Assert.Equal(0, js.Evaluate("Object.keys(store).filter(function (k) { return k.indexOf('snapshot:') === 0 || k === 'lastActor'; }).length").AsNumber());
        Assert.True(Await(js, "flowosOfflineSnapshot.isEnabled('A')").AsBoolean());
    }

    [Fact]
    public void ASnapshotWithNoLastActorRecord_IsDeletedNotDrawn()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR)], sessionEnd)");
        js.Execute("delete store['lastActor'];");
        Assert.True(Await(js, "flowosOfflineSnapshot.read()").IsNull());
        Assert.False(js.Evaluate("'snapshot:A' in store").AsBoolean());
    }

    [Fact]
    public void ASnapshotOfAnotherActorThanTheLastOne_IsDeletedNotDrawn()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR)], sessionEnd)");
        js.Execute("store['lastActor'] = { actorId: 'B' }; store['snapshot:B'] = { actorId: 'A', writtenAt: NOW, expiresAt: NOW + DAY, entries: [] };");
        Assert.True(Await(js, "flowosOfflineSnapshot.read()").IsNull());
        Assert.False(js.Evaluate("'snapshot:A' in store || 'snapshot:B' in store").AsBoolean());
    }

    [Fact]
    public void TheNextWrite_ReplacesTheEntries_ItDoesNotAppend()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR, { title: 'Old' }), entry(2 * HOUR, { title: 'Old 2' })], sessionEnd)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(3 * HOUR, { title: 'New' })], sessionEnd)");
        Await(js, "flowosOfflineSnapshot.read()");
        Assert.Equal(1, js.Evaluate("out.entries.length").AsNumber());
        Assert.Equal("New", js.Evaluate("out.entries[0].title").AsString());
    }

    [Fact]
    public void OnlyTheNextFourteenDays_AndAtMostThirtyEntries_AreKept()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        js.Execute("var many = []; for (var i = 1; i <= 40; i++) many.push(entry(i * HOUR)); many.push(entry(15 * DAY, { title: 'Too far' })); many.push(entry(-HOUR, { title: 'Past' }));");
        Await(js, "flowosOfflineSnapshot.write('A', 's', many, sessionEnd)");
        Await(js, "flowosOfflineSnapshot.read()");
        Assert.Equal(30, js.Evaluate("out.entries.length").AsNumber());
        Assert.False(js.Evaluate("out.entries.some(function (e) { return e.title === 'Too far' || e.title === 'Past'; })").AsBoolean());
    }

    // #11449 — classes of one start (and one end) keep one order whatever order the page gave them in: the title decides.
    [Fact]
    public void ClassesOfOneStart_AreKeptInOneOrder_WhateverOrderTheyCameIn()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR, { title: 'C' }), entry(HOUR, { title: 'A' }), entry(HOUR, { title: 'B' })], sessionEnd)");
        Await(js, "flowosOfflineSnapshot.read()");
        Assert.Equal("A,B,C", js.Evaluate("out.entries.map(function (e) { return e.title; }).join(',')").AsString());
    }

    [Fact]
    public void SignOut_ClearsTheSnapshot_ButKeepsTheChoice()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR)], sessionEnd)");
        // What the script does on load of /account/sign-in?signedOut=1 (the redirect of HandleLogout); an ordinary URL does nothing.
        Await(js, "flowosOfflineSnapshot.handleLocation('?tab=1')");
        Assert.True(js.Evaluate("'snapshot:A' in store").AsBoolean());
        Await(js, "flowosOfflineSnapshot.handleLocation('?x=1&signedOut=1')");
        Assert.True(Await(js, "flowosOfflineSnapshot.read()").IsNull());
        Assert.True(Await(js, "flowosOfflineSnapshot.isEnabled('A')").AsBoolean());
    }

    [Fact]
    public void SigningInAsAnotherActor_RemovesWhatTheFirstLeft()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR)], sessionEnd)");
        Await(js, "flowosOfflineSnapshot.sync('B', 's')");
        Assert.Equal(0, js.Evaluate("Object.keys(store).filter(function (k) { return k.indexOf('snapshot:') === 0 || k === 'lastActor'; }).length").AsNumber());
    }

    [Fact]
    public void ASwitchOfTheScope_RemovesTheSnapshot_AndTheSameScopeKeepsIt()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.write('A', 'Student', [entry(HOUR)], sessionEnd)");
        Await(js, "flowosOfflineSnapshot.sync('A', 'Student')");
        Assert.True(js.Evaluate("'snapshot:A' in store").AsBoolean());
        Await(js, "flowosOfflineSnapshot.sync('A', 'Teacher')");
        Assert.False(js.Evaluate("'snapshot:A' in store").AsBoolean());
    }

    [Fact]
    public void ErasureOnThisDevice_RemovesTheSnapshotAndTheChoice()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR)], sessionEnd)");
        Await(js, "flowosOfflineSnapshot.clearAll()");
        Assert.Equal(0, js.Evaluate("Object.keys(store).length").AsNumber());
    }

    [Fact]
    public void SwitchingOff_DeletesTheSnapshotOnTheSpot_AndTheChoiceWithIt()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR)], sessionEnd)");
        Await(js, "flowosOfflineSnapshot.setEnabled('A', false)");
        // Nothing of the person's schedule is left; only the mark that the one-time offer is over for this person stays.
        Assert.Equal("offerDone:A", js.Evaluate("Object.keys(store).join(',')").AsString());
        Assert.False(Await(js, "flowosOfflineSnapshot.isEnabled('A')").AsBoolean());
    }

    [Fact]
    public void SeveralTabs_LastWriteWins_AndAnotherActorsTabNeverMixesWithTheFirst()
    {
        var js = Load();
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Await(js, "flowosOfflineSnapshot.setEnabled('B', true)");
        // Tab 1 and tab 2 of A write in turn; then a tab of B (the phone changed hands while a tab stayed open) writes.
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(HOUR, { title: 'tab 1' })], sessionEnd)");
        Await(js, "flowosOfflineSnapshot.write('A', 's', [entry(2 * HOUR, { title: 'tab 2' })], sessionEnd)");
        Await(js, "flowosOfflineSnapshot.read()");
        Assert.Equal("tab 2", js.Evaluate("out.entries[0].title").AsString());
        Await(js, "flowosOfflineSnapshot.write('B', 's', [entry(3 * HOUR, { title: 'tab of B' })], sessionEnd)");
        Assert.False(js.Evaluate("'snapshot:A' in store").AsBoolean());
        Await(js, "flowosOfflineSnapshot.read()");
        Assert.Equal("B", js.Evaluate("out.actorId").AsString());
        Assert.Equal(1, js.Evaluate("out.entries.length").AsNumber());
    }

    [Fact]
    public void WithNoIndexedDb_EveryCallAnswersEmptyAndNothingThrows()
    {
        var engine = new Engine();
        engine.Execute(ReadShipped());
        engine.Execute("var r; flowosOfflineSnapshot.write('A', 's', [], new Date(Date.now() + 1000).toISOString()).then(function (v) { r = v; });");
        engine.Advanced.ProcessTasks();
        Assert.False(engine.Evaluate("r").AsBoolean());
    }

    // ── the one-time offer of an installed PWA (board ActualOfferSnapshot) ──

    [Fact]
    public void TheOffer_IsNeverShownInABrowserTab()
    {
        var js = Load();
        Assert.False(Await(js, "flowosOfflineSnapshot.offer('A')").AsBoolean());
        Assert.Equal(0, js.Evaluate("Object.keys(store).length").AsNumber());
    }

    [Fact]
    public void TheOffer_IsShownInAnInstalledPwa_AndTheThirtyDaysRunFromTheFirstSight()
    {
        var js = Load();
        js.Execute("matchMedia = function (q) { return { matches: q === '(display-mode: standalone)' }; };");
        Assert.True(Await(js, "flowosOfflineSnapshot.offer('A')").AsBoolean());
        Assert.Equal(js.Evaluate("NOW").AsNumber(), js.Evaluate("store['offerSeen:A']").AsNumber());

        js.Execute("flowosOfflineSnapshot.useClock(function () { return NOW + 29 * DAY; });");
        Assert.True(Await(js, "flowosOfflineSnapshot.offer('A')").AsBoolean());
        Assert.Equal(js.Evaluate("NOW").AsNumber(), js.Evaluate("store['offerSeen:A']").AsNumber());

        js.Execute("flowosOfflineSnapshot.useClock(function () { return NOW + 30 * DAY; });");
        Assert.False(Await(js, "flowosOfflineSnapshot.offer('A')").AsBoolean());
    }

    [Fact]
    public void TheOffer_IsOverOnceTheSwitchWasTurnedOn_AndSwitchingOffDoesNotBringItBack()
    {
        var js = Load();
        js.Execute("matchMedia = function () { return { matches: true }; };");
        Assert.True(Await(js, "flowosOfflineSnapshot.offer('A')").AsBoolean());
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Assert.False(Await(js, "flowosOfflineSnapshot.offer('A')").AsBoolean());
        Await(js, "flowosOfflineSnapshot.setEnabled('A', false)");
        Assert.False(Await(js, "flowosOfflineSnapshot.offer('A')").AsBoolean());
    }

    [Fact]
    public void TheOffer_BelongsToThePerson_NotToTheDevice()
    {
        var js = Load();
        js.Execute("matchMedia = function () { return { matches: true }; };");
        Await(js, "flowosOfflineSnapshot.setEnabled('A', true)");
        Assert.True(Await(js, "flowosOfflineSnapshot.offer('B')").AsBoolean());
    }

    [Fact]
    public void SignOut_DoesNotRestartTheOffersThirtyDays()
    {
        var js = Load();
        js.Execute("matchMedia = function () { return { matches: true }; };");
        Await(js, "flowosOfflineSnapshot.offer('A')");
        Await(js, "flowosOfflineSnapshot.handleLocation('?signedOut=1')");
        Assert.True(js.Evaluate("'offerSeen:A' in store").AsBoolean());
    }

    private static Engine Load()
    {
        var engine = new Engine();
        engine.Execute(Stub + ReadShipped() + Wire);
        return engine;
    }

    // Runs a promise-returning expression to completion and returns what it resolved to; the value is also left in `out`.
    private static Jint.Native.JsValue Await(Engine js, string expression)
    {
        js.Execute($"run({expression});");
        js.Advanced.ProcessTasks();
        return js.Evaluate("out === undefined ? null : out");
    }

    private static string ReadShipped()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/offline-snapshot.js";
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
