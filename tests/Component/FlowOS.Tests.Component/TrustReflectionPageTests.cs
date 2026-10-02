using System.Security.Claims;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class TrustReflectionPageTests : FlowOSTestContext
{
    private readonly FakeTrustReflectionClient _client = new();

    public TrustReflectionPageTests()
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

    [Fact]
    public void Renders_Recap_And_The_Unobtrusive_Question()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);

        var cut = RenderPage(occurrenceId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Ранкова практика", cut.Markup);
            Assert.Contains("Олена Кравець", cut.Markup);
            // #2557 — TrustReflectionPage's prompts are localized now; under the invariant/EN test
            // culture they render in English (were hardcoded Ukrainian literals).
            Assert.Contains("Did this event change your trust?", cut.Markup);
            Assert.Contains("Yes, it changed", cut.Markup);
            Assert.Contains("No, no change", cut.Markup);
        });
        // Direction choices are hidden until the student says "Yes".
        Assert.DoesNotContain("Strengthened", cut.Markup);
    }

    [Fact]
    public void Yes_Reveals_Per_Role_Direction_Choices()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        var cut = RenderPage(occurrenceId);

        ClickText(cut, "Yes, it changed");

        cut.WaitForAssertion(() =>
        {
            // One row per pending edge (teacher + host), each with both directions.
            Assert.Equal(2, cut.FindAll(".tr-edge").Count);
            Assert.Contains("Strengthened", cut.Markup);
            Assert.Contains("Weakened", cut.Markup);
        });
    }

    [Fact]
    public async Task Save_Issues_Strengthened_Signal_For_The_Chosen_Edge()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        var cut = RenderPage(occurrenceId);

        ClickText(cut, "Yes, it changed");
        // First "Strengthened" belongs to the teacher row (rendered first).
        cut.FindAll("button").First(b => b.TextContent.Contains("Strengthened", StringComparison.Ordinal)).Click();
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.True(dock.CanSave));
        await cut.InvokeAsync(() => dock.Current!.OnSave.InvokeAsync());

        cut.WaitForAssertion(() =>
        {
            var issued = Assert.Single(_client.Issued);
            Assert.Equal(TeacherSubject, issued.Subject);
            Assert.Equal(ActRole.Teacher, issued.EdgeKind);
            Assert.Equal(TrustSentiment.Strengthened, issued.Sentiment);
            Assert.Contains("was saved", cut.Markup);
        });
    }

    // #6855, component-canon §4a — a form's actions live in the shell dock only. The page draws no dock
    // of its own; the two keys are handed to ShellDockState once the trust question is open.
    [Fact]
    public void Trust_Step_Puts_Its_Keys_In_The_Shell_Dock_And_Draws_No_Dock_Of_Its_Own()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = RenderPage(occurrenceId);

        cut.WaitForAssertion(() => Assert.Contains("Did this event change your trust?", cut.Markup));
        Assert.False(dock.ContextActive);

        ClickText(cut, "Yes, it changed");

        cut.WaitForAssertion(() => Assert.True(dock.ContextActive));
        Assert.Empty(cut.FindAll(".tr-dock"));
        Assert.Equal("Save", dock.Current!.SaveLabel);
        Assert.Equal("Later", dock.Current.CloseLabel);
        Assert.False(dock.CanSave);

        cut.FindAll("button").First(b => b.TextContent.Contains("Strengthened", StringComparison.Ordinal)).Click();
        Assert.True(dock.CanSave);
    }

    [Fact]
    public async Task Dock_Is_Released_When_The_Page_Is_Disposed()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = RenderPage(occurrenceId);
        ClickText(cut, "Yes, it changed");
        cut.WaitForAssertion(() => Assert.True(dock.ContextActive));

        await DisposeComponentsAsync();

        Assert.False(dock.ContextActive);
    }

    [Fact]
    public void No_Change_Writes_No_Signal()
    {
        var occurrenceId = Guid.NewGuid();
        SeedTwoEdges(occurrenceId);
        var cut = RenderPage(occurrenceId);

        ClickText(cut, "No, no change");

        cut.WaitForAssertion(() => Assert.Contains("nothing recorded", cut.Markup));
        Assert.Empty(_client.Issued);
    }

    [Fact]
    public void Nothing_Pending_Shows_Already_Handled_State()
    {
        _client.Model = null;

        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("already reflected on, nobody else was there to reflect on, or the window is closed", cut.Markup));
    }

    [Fact]
    public void Presence_Gate_Is_Shown_When_Presence_Is_Unsettled()
    {
        var occurrenceId = Guid.NewGuid();
        _client.Model = PresenceGate(occurrenceId, ClosingPresence.SelfAttestable);

        var cut = RenderPage(occurrenceId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Were you at this class?", cut.Markup);
            Assert.Contains("Yes, I was", cut.Markup);
            Assert.Contains("No, I wasn't", cut.Markup);
        });
        // The trust question is unreachable until presence is confirmed.
        Assert.DoesNotContain("Did this event change your trust?", cut.Markup);
    }

    [Fact]
    public void Confirming_Presence_Records_It_And_Advances_To_The_Trust_Gate()
    {
        var occurrenceId = Guid.NewGuid();
        _client.Model = PresenceGate(occurrenceId, ClosingPresence.SelfAttestable);
        // After the self-attest the aggregate is Present and raises its edges; the reload returns them.
        _client.ModelAfterConfirm = SettledWithTwoEdges(occurrenceId);

        var cut = RenderPage(occurrenceId);
        ClickText(cut, "Yes, I was");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, _client.ConfirmCalls);
            Assert.Contains("Did this event change your trust?", cut.Markup);
        });
    }

    [Fact]
    public void Declining_Presence_Ends_The_Visit_With_No_Trust_Gate_And_No_Signal()
    {
        var occurrenceId = Guid.NewGuid();
        _client.Model = PresenceGate(occurrenceId, ClosingPresence.SelfAttestable);

        var cut = RenderPage(occurrenceId);
        ClickText(cut, "No, I wasn't");

        cut.WaitForAssertion(() =>
        {
            // A terminal no-op — no domain command, no trust question, no signal.
            Assert.Equal(0, _client.ConfirmCalls);
            Assert.DoesNotContain("Did this event change your trust?", cut.Markup);
        });
        Assert.Empty(_client.Issued);
    }

    [Fact]
    public void WalkIn_Corroboration_Gate_Is_Shown_For_An_Uncorroborated_Host_Marked_WalkIn()
    {
        // #4068 — a Present, host-marked walk-in is not Settled: its trust edges are dormant (#3241/#3089)
        // until corroborated, so it must still show the presence gate rather than skip straight to an
        // empty trust question.
        var occurrenceId = Guid.NewGuid();
        _client.Model = PresenceGate(occurrenceId, ClosingPresence.WalkInCorroborable);

        var cut = RenderPage(occurrenceId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Were you at this class?", cut.Markup);
            Assert.Contains("Yes, I was", cut.Markup);
        });
        Assert.DoesNotContain("Did this event change your trust?", cut.Markup);
    }

    [Fact]
    public void Corroborating_A_WalkIn_Wakes_Its_Edges_And_Advances_To_The_Trust_Gate()
    {
        // #4068 — corroborating a dormant walk-in is what wakes its edges; the reload then returns them,
        // exactly as a timeout self-attest's reload does.
        var occurrenceId = Guid.NewGuid();
        _client.Model = PresenceGate(occurrenceId, ClosingPresence.WalkInCorroborable);
        _client.ModelAfterConfirm = SettledWithTwoEdges(occurrenceId);

        var cut = RenderPage(occurrenceId);
        ClickText(cut, "Yes, I was");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, _client.ConfirmCalls);
            Assert.Contains("Did this event change your trust?", cut.Markup);
        });
    }

    [Fact]
    public void Settled_Presence_Skips_The_Gate_Straight_To_The_Trust_Question()
    {
        var occurrenceId = Guid.NewGuid();
        _client.Model = SettledWithTwoEdges(occurrenceId);

        var cut = RenderPage(occurrenceId);

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("Were you at this class?", cut.Markup);
            Assert.Contains("Did this event change your trust?", cut.Markup);
        });
        Assert.Equal(0, _client.ConfirmCalls);
    }

    private static void ClickText(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string text)
        => cut.FindAll("button").First(b => b.TextContent.Contains(text, StringComparison.Ordinal)).Click();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid occurrenceId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Student"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Student),
            // NO tenant claim — and that is the point (#2595). A student is a PLATFORM user and never has
            // one, because a person is not owned by a studio (anti-capture, Article II). This test used to
            // hand the principal a tenant_id that no real student has, so it stayed green while the page
            // demanded exactly that claim and was unreachable by every student alive. The fixture invented
            // the precondition that made the page work.
            new Claim("platform_actor_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<TrustReflectionPage>(child => child
                .Add(c => c.OccurrenceId, occurrenceId)));
    }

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
        public List<IssuedSignal> Issued { get; } = [];

        public Task<TrustReflectionViewModel?> GetAsync(Guid selfActor, Guid occurrenceId, CancellationToken cancellationToken)
            => Task.FromResult(_confirmed && ModelAfterConfirm is not null ? ModelAfterConfirm : Model);

        public Task<ConfirmPresenceOutcome> ConfirmPresenceAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken)
        {
            ConfirmCalls++;
            if (PresenceOutcome == ConfirmPresenceOutcome.Confirmed)
                _confirmed = true;
            return Task.FromResult(PresenceOutcome);
        }

        public Task IssueAsync(Guid occurrenceId, Guid selfActor, Guid subject, ActRole edgeKind, TrustSentiment sentiment, CancellationToken cancellationToken)
        {
            Issued.Add(new IssuedSignal(subject, edgeKind, sentiment));
            return Task.CompletedTask;
        }
    }
}
