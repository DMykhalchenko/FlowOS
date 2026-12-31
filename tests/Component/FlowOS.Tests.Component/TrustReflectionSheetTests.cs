using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class TrustReflectionSheetTests : FlowOSTestContext
{
    private readonly FakeTrustReflectionClient _client = new();

    public TrustReflectionSheetTests()
    {
        Services.AddSingleton<ITrustReflectionClient>(_client);
    }

    private static readonly Guid TeacherSubject = Guid.NewGuid();
    private static readonly Guid HostSubject = Guid.NewGuid();

    private static TrustReflectionViewModel SettledWithTwoEdges(Guid occurrenceId) =>
        new(
            occurrenceId,
            "Ранкова практика",
            DateTimeOffset.UtcNow.AddHours(-3),
            DateTimeOffset.UtcNow.AddHours(-2),
            "My Studio",
            "Олена Кравець",
            8,
            [
                new ReflectionEdgeView(TeacherSubject, ActRole.Teacher, "Олена Кравець", "знання й практика"),
                new ReflectionEdgeView(HostSubject, ActRole.Host, "My Studio", "умови й безпека"),
            ],
            ClosingPresence.Settled);

    // Presence unsettled: no edges yet (the aggregate yields none until Present) and the gate is shown.
    private static TrustReflectionViewModel PresenceGate(Guid occurrenceId, ClosingPresence presence) =>
        new(
            occurrenceId,
            "Ранкова практика",
            DateTimeOffset.UtcNow.AddHours(-3),
            DateTimeOffset.UtcNow.AddHours(-2),
            "My Studio",
            "Олена Кравець",
            8,
            [],
            presence);

    // A settled participant skips the presence gate straight to the trust question — the default for the
    // pre-#3144 trust tests, which asserted the trust flow.
    private void SeedTwoEdges(Guid occurrenceId) => _client.Model = SettledWithTwoEdges(occurrenceId);

    private int _done;
    private int _closed;

    [Fact]
    public void Renders_The_Class_The_Window_And_The_Question_With_No_Table_Yet()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);

        var cut = RenderSheet(occurrenceId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Ранкова практика", cut.Markup);
            // D20-T2 (#12046): the window is the time to answer — an issued signal cannot be changed (act.trust_signal_already_issued).
            var when = cut.Find("[data-testid=trust-reflection-when]").TextContent;
            Assert.Contains("you can answer until", when);
            Assert.DoesNotContain("change", when);
            Assert.Contains("Did the class affect trust?", cut.Markup);
        });
        // «Ні» is the default: no table, no circles, until «Так».
        Assert.Equal("true", cut.Find("[data-testid=trust-reflection-no]").GetAttribute("aria-checked"));
        Assert.Empty(cut.FindAll("[data-testid=trust-reflection-edge]"));
    }

    [Fact]
    public void Yes_Reveals_One_Row_Per_Person_Or_Space_With_Two_Circles()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        var cut = RenderSheet(occurrenceId);

        cut.WaitForElement("[data-testid=trust-reflection-yes]").Click();

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll("[data-testid=trust-reflection-edge]");
            Assert.Equal(2, rows.Count);
            Assert.All(rows, r =>
            {
                Assert.Single(r.QuerySelectorAll("[data-testid=trust-reflection-up]"));
                Assert.Single(r.QuerySelectorAll("[data-testid=trust-reflection-down]"));
            });
        });
    }

    [Fact]
    public async Task Done_Issues_The_Chosen_Signal_And_Closes_The_Sheet_As_Answered()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = RenderSheet(occurrenceId);

        cut.WaitForElement("[data-testid=trust-reflection-yes]").Click();
        cut.FindAll("[data-testid=trust-reflection-up]")[0].Click();
        await cut.InvokeAsync(() => DoneKey(dock).OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            var issued = Assert.Single(_client.Issued);
            Assert.Equal(TeacherSubject, issued.Subject);
            Assert.Equal(ActRole.Teacher, issued.EdgeKind);
            Assert.Equal(TrustSentiment.Strengthened, issued.Sentiment);
            Assert.Equal(1, _done);
        });
    }

    [Fact]
    public void The_Space_Row_Draws_The_Spaces_Logo_And_A_Teacher_Row_Keeps_Initials()
    {
        var occurrenceId = Guid.NewGuid();
        _client.Model = SettledWithTwoEdges(occurrenceId) with
        {
            Edges =
            [
                new ReflectionEdgeView(TeacherSubject, ActRole.Teacher, "Олена Кравець", "знання й практика"),
                new ReflectionEdgeView(HostSubject, ActRole.Host, "My Studio", "умови й безпека", "/media/logo-ref-1"),
                new ReflectionEdgeView(Guid.NewGuid(), ActRole.Teacher, "Ірина Мороз", "знання й практика", "/media/face-ref-1"),
            ],
        };
        var cut = RenderSheet(occurrenceId);
        cut.WaitForElement("[data-testid=trust-reflection-yes]").Click();

        var rows = cut.FindAll("[data-testid=trust-reflection-edge]");
        Assert.Equal("/media/logo-ref-1", rows[1].QuerySelector(".trs-photo")!.GetAttribute("src"));
        Assert.Null(rows[0].QuerySelector(".trs-photo"));

        // #13943 — the light ground of the dark theme is the logo's alone.
        Assert.Contains("space-logo", rows[1].QuerySelector(".trs-photo")!.ClassList);
        Assert.DoesNotContain("space-logo", rows[2].QuerySelector(".trs-photo")!.ClassList);
    }

    [Fact]
    public async Task Done_Shows_Credited_When_The_Class_Changed_Something_And_Its_Done_Key_Closes_The_Sheet()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        _client.Credit = new ClassCreditView(6, [new CreditedBadgeView("П'ять візитів", "П'ять занять")]);
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = RenderSheet(occurrenceId);
        cut.WaitForElement("[data-testid=trust-reflection-no]");

        await cut.InvokeAsync(() => DoneKey(dock).OnClick.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(0, _done);
            Assert.Equal("Credited", cut.Find("[data-testid=trust-reflection-credited]").TextContent);
            Assert.Contains("6", cut.Find("[data-testid=trust-reflection-credit-streak]").TextContent);
            Assert.Contains("П'ять візитів", cut.Find("[data-testid=trust-reflection-credit-badge]").TextContent);
        });
        await cut.InvokeAsync(() => DoneKey(dock).OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.Equal(1, _done));
    }

    [Fact]
    public async Task Credited_Names_The_Plan_Step_And_Draws_One_Segment_Per_Step()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        _client.Credit = new ClassCreditView(null, [], [new CreditedStepView("Основи віньяси", 4, 8)]);
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = RenderSheet(occurrenceId);
        cut.WaitForElement("[data-testid=trust-reflection-no]");

        await cut.InvokeAsync(() => DoneKey(dock).OnClick.InvokeAsync());

        var step = cut.WaitForElement("[data-testid=trust-reflection-credit-step]");
        Assert.Contains("Основи віньяси", step.TextContent);
        Assert.Contains("step 4 of 8", step.TextContent);
        Assert.Equal(8, step.QuerySelectorAll(".trs-credit-seg").Length);
        Assert.Equal(4, step.QuerySelectorAll(".trs-credit-seg--done").Length);
    }

    [Fact]
    public async Task Done_Shows_Only_What_Changed_The_Streak_Row_Is_Absent_Without_A_Streak()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        _client.Credit = new ClassCreditView(null, [new CreditedBadgeView("П'ять візитів", null)]);
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = RenderSheet(occurrenceId);
        cut.WaitForElement("[data-testid=trust-reflection-no]");

        await cut.InvokeAsync(() => DoneKey(dock).OnClick.InvokeAsync());

        cut.WaitForElement("[data-testid=trust-reflection-credit-badge]");
        Assert.Empty(cut.FindAll("[data-testid=trust-reflection-credit-streak]"));
    }

    [Fact]
    public async Task A_Second_Tap_On_The_Chosen_Circle_Clears_It_And_Nothing_Is_Written()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = RenderSheet(occurrenceId);

        cut.WaitForElement("[data-testid=trust-reflection-yes]").Click();
        cut.FindAll("[data-testid=trust-reflection-down]")[1].Click();
        Assert.Equal("true", cut.FindAll("[data-testid=trust-reflection-down]")[1].GetAttribute("aria-checked"));
        cut.FindAll("[data-testid=trust-reflection-down]")[1].Click();
        Assert.Equal("false", cut.FindAll("[data-testid=trust-reflection-down]")[1].GetAttribute("aria-checked"));
        await cut.InvokeAsync(() => DoneKey(dock).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(1, _done));
        Assert.Empty(_client.Issued);
    }

    [Fact]
    public async Task No_Then_Done_Writes_Nothing()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = RenderSheet(occurrenceId);
        cut.WaitForElement("[data-testid=trust-reflection-no]");

        await cut.InvokeAsync(() => DoneKey(dock).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(1, _done));
        Assert.Empty(_client.Issued);
    }

    // The board's mobile dock is one key, «Готово»; «Пізніше» is the sheet closing, not a key.
    [Fact]
    public async Task The_Dock_Holds_The_One_Done_Key_Of_The_Sheet_And_Is_Released_With_It()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = RenderSheet(occurrenceId);
        cut.WaitForElement("[data-testid=trust-reflection-no]");

        var key = DoneKey(dock);
        Assert.Equal("Done", key.Label);
        Assert.Equal(DockKeyKind.Primary, key.Kind);
        Assert.Single(dock.Current!.Keys!);

        await DisposeComponentsAsync();

        Assert.False(dock.ContextActive);
    }

    [Fact]
    public async Task A_Failed_Save_Says_So_Keeps_The_Choices_And_Does_Not_Close()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        _client.IssueFails = true;
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = RenderSheet(occurrenceId);

        cut.WaitForElement("[data-testid=trust-reflection-yes]").Click();
        cut.FindAll("[data-testid=trust-reflection-up]")[0].Click();
        await cut.InvokeAsync(() => DoneKey(dock).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("Couldn't save", cut.Find("[data-testid=trust-reflection-notice]").TextContent));
        Assert.Equal(0, _done);
        Assert.Equal("true", cut.FindAll("[data-testid=trust-reflection-up]")[0].GetAttribute("aria-checked"));
    }

    [Fact]
    public void Nothing_Pending_Says_So_And_Offers_No_Key()
    {
        _client.Model = null;
        var dock = Services.GetRequiredService<ShellDockState>();

        var cut = RenderSheet(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid=trust-reflection-gone]")));
        Assert.Empty(dock.Current!.Keys!);
    }

    [Fact]
    public void Presence_Is_Asked_Alone_When_The_Participant_Was_Not_Marked()
    {
        var occurrenceId = Guid.NewGuid();
        _client.Model = PresenceGate(occurrenceId, ClosingPresence.SelfAttestable);

        var cut = RenderSheet(occurrenceId);

        cut.WaitForAssertion(() => Assert.Contains("You were not marked", cut.Markup));
        // One question at a time: the trust question is not reachable until presence is settled.
        Assert.DoesNotContain("Did the class affect trust?", cut.Markup);
    }

    [Fact]
    public void Confirming_Presence_Records_It_And_Moves_To_The_Trust_Question()
    {
        var occurrenceId = Guid.NewGuid();
        _client.Model = PresenceGate(occurrenceId, ClosingPresence.SelfAttestable);
        _client.ModelAfterConfirm = SettledWithTwoEdges(occurrenceId);

        var cut = RenderSheet(occurrenceId);
        cut.WaitForElement("[data-testid=trust-reflection-presence-yes]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, _client.ConfirmCalls);
            Assert.Contains("Did the class affect trust?", cut.Markup);
        });
    }

    [Fact]
    public void Declining_Presence_Writes_Nothing_And_Ends_The_Sheet()
    {
        var occurrenceId = Guid.NewGuid();
        _client.Model = PresenceGate(occurrenceId, ClosingPresence.SelfAttestable);

        var cut = RenderSheet(occurrenceId);
        cut.WaitForElement("[data-testid=trust-reflection-presence-no]").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, _done));
        Assert.Equal(0, _client.ConfirmCalls);
        Assert.Empty(_client.Issued);
        Assert.Equal(1, _client.FinishCalls);
    }

    // #13699 — «Ні» stored nothing, so the row was back in «Потребує дії» after a reload.
    [Fact]
    public async Task Done_On_No_Stores_That_The_Question_Was_Answered_And_No_Signal()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = RenderSheet(occurrenceId);
        cut.WaitForElement("[data-testid=trust-reflection-no]");

        await cut.InvokeAsync(() => DoneKey(dock).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(1, _done));
        Assert.Equal(1, _client.FinishCalls);
        Assert.Empty(_client.Issued);
    }

    [Fact]
    public async Task Done_After_A_Failure_Halfway_Sends_Only_What_Was_Not_Stored()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        _client.FinishFails = true;
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = RenderSheet(occurrenceId);
        cut.WaitForElement("[data-testid=trust-reflection-yes]").Click();
        cut.FindAll("[data-testid=trust-reflection-up]")[0].Click();

        await cut.InvokeAsync(() => DoneKey(dock).OnClick.InvokeAsync());
        Assert.Equal(0, _done);

        _client.FinishFails = false;
        await cut.InvokeAsync(() => DoneKey(dock).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal(1, _done));
        Assert.Single(_client.Issued);
        Assert.Equal(1, _client.FinishCalls);
    }

    // #4068 — a Present, host-marked walk-in is not Settled: its edges are dormant until corroborated, so it still gets the presence question.
    [Fact]
    public void A_WalkIn_Is_Asked_Presence_And_Corroborating_It_Wakes_Its_Edges()
    {
        var occurrenceId = Guid.NewGuid();
        _client.Model = PresenceGate(occurrenceId, ClosingPresence.WalkInCorroborable);
        _client.ModelAfterConfirm = SettledWithTwoEdges(occurrenceId);

        var cut = RenderSheet(occurrenceId);
        cut.WaitForAssertion(() => Assert.Contains("You were not marked", cut.Markup));
        cut.Find("[data-testid=trust-reflection-presence-yes]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, _client.ConfirmCalls);
            Assert.Contains("Did the class affect trust?", cut.Markup);
        });
    }

    [Fact]
    public void A_Participant_The_Host_Marked_Is_Not_Asked_Presence()
    {
        var occurrenceId = Guid.NewGuid();
        _client.Model = SettledWithTwoEdges(occurrenceId);

        var cut = RenderSheet(occurrenceId);

        cut.WaitForAssertion(() => Assert.Contains("Did the class affect trust?", cut.Markup));
        Assert.DoesNotContain("You were not marked", cut.Markup);
        Assert.Equal(0, _client.ConfirmCalls);
    }

    private static readonly NextClass Offered = new(
        Guid.NewGuid(), "Вечірня віньяса", new DateTimeOffset(2099, 10, 14, 16, 0, 0, TimeSpan.Zero), "Yoga", "Марія Бондар", Guid.NewGuid(), new DateTimeOffset(2099, 10, 12, 17, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Credited_Offers_The_Next_Class_First_And_Its_Key_Asks_The_Page_To_Book_It()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        _client.Credit = new ClassCreditView(6, []);
        NextClass? booked = null;
        var cut = RenderSheet(occurrenceId, () => Task.FromResult<NextClass?>(Offered), next => booked = next);
        cut.WaitForAssertion(() => cut.Find("[data-testid=trust-reflection-no]"));

        await cut.InvokeAsync(() => DoneKey(Services.GetRequiredService<ShellDockState>()).OnClick.InvokeAsync());

        var row = cut.WaitForElement("[data-testid=trust-reflection-next]");
        Assert.Contains("Next class", row.TextContent);
        Assert.Contains("Марія Б.", row.TextContent);
        Assert.DoesNotContain("Бондар", row.TextContent);
        Assert.Equal("trust-reflection-next", cut.Find(".trs-credit").FirstElementChild!.GetAttribute("data-testid"));
        // Board ReflectDoneNext: beside the offer «Готово» is not the main key.
        var done = DoneKey(Services.GetRequiredService<ShellDockState>());
        Assert.Equal((DockKeyKind.Default, true), (done.Kind, done.TakeLabel));
        cut.Find("[data-testid=trust-reflection-next] .trs-next-book").Click();
        cut.WaitForAssertion(() => Assert.Equal(Offered.SlotId, booked?.SlotId));
    }

    [Fact]
    public async Task Credited_With_Nothing_To_Offer_Has_No_Next_Row()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        _client.Credit = new ClassCreditView(6, []);
        var cut = RenderSheet(occurrenceId, () => Task.FromResult<NextClass?>(null), _ => { });
        cut.WaitForAssertion(() => cut.Find("[data-testid=trust-reflection-no]"));

        await cut.InvokeAsync(() => DoneKey(Services.GetRequiredService<ShellDockState>()).OnClick.InvokeAsync());

        cut.WaitForAssertion(() => cut.Find("[data-testid=trust-reflection-credit-streak]"));
        Assert.Empty(cut.FindAll("[data-testid=trust-reflection-next]"));
        Assert.Equal(DockKeyKind.Primary, DoneKey(Services.GetRequiredService<ShellDockState>()).Kind);
    }

    // #13864 — a host with no dock: the keys are inside the sheet, and pressing the one there answers.
    [Fact]
    public void Without_A_Dock_The_Key_Of_The_Sheet_Answers()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        Assert.Empty(RenderSheet(occurrenceId).FindAll(".trs--keys"));
        var cut = Render<TrustReflectionSheet>(p => p.Add(x => x.Actor, Guid.NewGuid()).Add(x => x.OccurrenceId, occurrenceId).Add(x => x.KeysInside, true)
            .Add(x => x.OnDone, EventCallback.Factory.Create(this, () => { _done++; })));

        cut.WaitForElement(".trs--keys .trs-foot button").Click();

        cut.WaitForAssertion(() => Assert.Equal((1, 1), (_done, _client.FinishCalls)));
    }

    // The app takes a person whose session has ended to the sign-in; the sheet hands every failure over first.
    [Fact]
    public async Task A_Failure_Is_Offered_To_The_Host_First()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        _client.FinishFails = true;
        var seen = new List<Exception>();
        var cut = Render<TrustReflectionSheet>(p => p.Add(x => x.Actor, Guid.NewGuid()).Add(x => x.OccurrenceId, occurrenceId)
            .Add(x => x.OnFailure, e => { seen.Add(e); return true; }).Add(x => x.OnDone, EventCallback.Factory.Create(this, () => { _done++; })));
        cut.WaitForElement("[data-testid=trust-reflection-no]");

        await cut.InvokeAsync(() => DoneKey(Services.GetRequiredService<ShellDockState>()).OnClick.InvokeAsync());

        Assert.Equal("finish failed", Assert.Single(seen).Message);
        Assert.Equal(0, _done);
    }

    private IRenderedComponent<TrustReflectionSheet> RenderSheet(Guid occurrenceId, Func<Task<NextClass?>> readNext, Action<NextClass> book)
        => Render<TrustReflectionSheet>(parameters => parameters
            .Add(p => p.Actor, Guid.NewGuid())
            .Add(p => p.OccurrenceId, occurrenceId)
            .Add(p => p.ReadNextClass, readNext)
            .Add(p => p.OnBook, EventCallback.Factory.Create(this, book)));

    private static DockKey DoneKey(ShellDockState dock) => Assert.Single(dock.Current!.Keys!);

    private IRenderedComponent<TrustReflectionSheet> RenderSheet(Guid occurrenceId)
        => Render<TrustReflectionSheet>(parameters => parameters
            .Add(p => p.Actor, Guid.NewGuid())
            .Add(p => p.OccurrenceId, occurrenceId)
            .Add(p => p.OnDone, EventCallback.Factory.Create(this, () => { _done++; }))
            .Add(p => p.OnClose, EventCallback.Factory.Create(this, () => { _closed++; })));

    private sealed record IssuedSignal(Guid Subject, ActRole EdgeKind, TrustSentiment Sentiment);

    private sealed class FakeTrustReflectionClient : ITrustReflectionClient
    {
        private bool _confirmed;

        public TrustReflectionViewModel? Model { get; set; }

        // What GetAsync returns AFTER a successful ConfirmPresenceAsync — mirrors the real reload, where
        // the now-Present participant sees the trust edges the confirmation raised.
        public TrustReflectionViewModel? ModelAfterConfirm { get; set; }
        public ConfirmPresenceOutcome PresenceOutcome { get; set; } = ConfirmPresenceOutcome.Confirmed;
        public int ConfirmCalls { get; private set; }
        public bool IssueFails { get; set; }
        public List<IssuedSignal> Issued { get; } = [];
        public int FinishCalls { get; private set; }
        public bool FinishFails { get; set; }

        public Task FinishAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken)
        {
            if (FinishFails)
                throw new InvalidOperationException("finish failed");

            FinishCalls++;
            return Task.CompletedTask;
        }

        public Task<TrustReflectionViewModel?> GetAsync(Guid selfActor, Guid occurrenceId, CancellationToken cancellationToken)
            => Task.FromResult(_confirmed && ModelAfterConfirm is not null ? ModelAfterConfirm : Model);

        public Task<ConfirmPresenceOutcome> ConfirmPresenceAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken)
        {
            ConfirmCalls++;
            if (PresenceOutcome == ConfirmPresenceOutcome.Confirmed)
                _confirmed = true;
            return Task.FromResult(PresenceOutcome);
        }

        public ClassCreditView Credit { get; set; } = ClassCreditView.None;

        public Task<ClassCreditView> GetCreditAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken) => Task.FromResult(Credit);

        public Task IssueAsync(Guid occurrenceId, Guid selfActor, Guid subject, ActRole edgeKind, TrustSentiment sentiment, CancellationToken cancellationToken)
        {
            if (IssueFails)
                throw new InvalidOperationException("issue failed");

            Issued.Add(new IssuedSignal(subject, edgeKind, sentiment));
            return Task.CompletedTask;
        }
    }
}
