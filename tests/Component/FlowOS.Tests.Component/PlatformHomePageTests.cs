using System.Security.Claims;
using FlowOS.Web.Components.Pages.Platform.Home;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The platform home (#5972), against its canon spec (<c>docs/ui/pages/platform/home/spec.md</c>).
/// </summary>
/// <remarks>
/// The assertions here are the ones a screenshot cannot make: that a Host is refused before any count is
/// read, that a count which could not be computed is NOT drawn as an empty queue, and that a capped read
/// which hit its cap is not drawn as complete.
/// </remarks>
public sealed class PlatformHomePageTests : FlowOSTestContext
{
    private readonly FakeWorkQueueClient _client = new();

    public PlatformHomePageTests()
    {
        Services.AddSingleton<IPlatformWorkQueueClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(new StubGate(true));
        Services.AddSingleton<IPlatformWeekClient>(new PlatformWeekPanelTests.FakeWeekClient());
        Services.AddSingleton<IPlatformAttentionClient>(new PlatformAttentionListTests.FakeAttentionClient());
    }

    [Fact]
    public void Host_IsRefused_AndNoCountIsEverFetched()
    {
        Services.AddSingleton<IPlatformAdminGate>(new StubGate(false));

        var cut = RenderHome();

        cut.WaitForAssertion(() => Assert.Contains("ph-state", cut.Markup));
        Assert.Empty(cut.FindAll(".ph-row-item"));
        // The gate runs before the data calls, not merely before the render — so nothing was read.
        Assert.Equal(0, _client.PrivacyCalls);
        Assert.Equal(0, _client.LeadCalls);
        Assert.Equal(0, _client.FeedbackCalls);
        Assert.Equal(0, _client.StuckOutboxCalls);
    }

    [Fact]
    public void QueueWithAnOverdueItem_ComesBeforeOneThatMerelyHasWork()
    {
        _client.Privacy = new PlatformQueueCount(Open: 3, Overdue: 1);
        _client.Leads = new PlatformQueueCount(Open: 5, Overdue: null);

        var cut = RenderHome();

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".ph-dot").Count));
        var dots = cut.FindAll(".ph-dot");
        Assert.Contains("attention", dots[0].ClassName);
        Assert.Contains("work", dots[1].ClassName);
        Assert.Equal("/platform/privacy-requests", cut.FindAll("a.ph-row")[0].GetAttribute("href"));
    }

    /// <summary>
    /// Unknown is not zero. A count that threw must not read as «Порожньо»: an operator who sees an empty
    /// queue stops looking, and the queue may be full.
    /// </summary>
    [Fact]
    public void CountThatCouldNotBeComputed_IsUnknown_NotAnEmptyQueue_AndDoesNotHideItsNeighbour()
    {
        _client.Privacy = PlatformQueueCount.Unknown;
        _client.Leads = new PlatformQueueCount(Open: 2, Overdue: null);
        _client.Feedback = new PlatformQueueCount(Open: 3, Overdue: null);
        _client.StuckOutbox = new PlatformQueueCount(Open: 4, Overdue: null);

        var cut = RenderHome();

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".ph-dot").Count));
        var dots = cut.FindAll(".ph-dot");
        // Both halves in one assertion on purpose: "the unknown row is not drawn as zero" passes for every
        // reason it could be absent, including a page that rendered nothing at all.
        Assert.Contains("work", dots[0].ClassName);
        Assert.Contains("work", dots[1].ClassName);
        Assert.Contains("work", dots[2].ClassName);
        Assert.Contains("unknown", dots[3].ClassName);
        Assert.Empty(cut.FindAll(".ph-dot.zero"));
        Assert.Single(cut.FindAll("button.ph-retry"));
        // An unknown row links nowhere: there is no known count to link a page to. Three known rows link.
        var links = cut.FindAll(".ph-rows")[0].QuerySelectorAll("a.ph-row");
        Assert.Equal(3, links.Length);
        Assert.DoesNotContain(links, l => l.GetAttribute("href") == "/platform/privacy-requests");
    }

    [Fact]
    public void RetryOnAnUnknownRow_ReadsThatQueueAgain_AndSettlesIt()
    {
        _client.Privacy = PlatformQueueCount.Unknown;
        _client.Leads = new PlatformQueueCount(Open: 0, Overdue: null);

        var cut = RenderHome();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.ph-retry")));

        // The page draws two lists from the same queue client (the phone's queues and the desktop's «Потребує уваги»), so the retry is
        // measured as what it ADDED: one more read of the privacy queue, none of the leads queue.
        var privacyBefore = _client.PrivacyCalls;
        var leadsBefore = _client.LeadCalls;
        _client.Privacy = new PlatformQueueCount(Open: 0, Overdue: 0);
        cut.Find("button.ph-retry").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("button.ph-retry")));
        Assert.Equal(privacyBefore + 1, _client.PrivacyCalls);
        Assert.Equal(leadsBefore, _client.LeadCalls);
    }

    [Fact]
    public void KnownEmptyQueues_ReadAsTheGoodState_WithNoRetryAndNoUnknown()
    {
        _client.Privacy = new PlatformQueueCount(Open: 0, Overdue: 0);
        _client.Leads = new PlatformQueueCount(Open: 0, Overdue: null);

        var cut = RenderHome();

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".ph-dot.zero").Count));
        Assert.Empty(cut.FindAll(".ph-dot.unknown"));
        Assert.Empty(cut.FindAll("button.ph-retry"));
    }

    /// <summary>
    /// A read capped at its limit that hit the limit is a lower bound; printing it bare would say the
    /// queue is exactly that long.
    /// </summary>
    [Fact]
    public void CappedCount_IsPrintedAsALowerBound()
    {
        _client.Privacy = new PlatformQueueCount(Open: 200, Overdue: 0, IsLowerBound: true);
        _client.Leads = new PlatformQueueCount(Open: 7, Overdue: null);

        var cut = RenderHome();

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".ph-dot").Count));
        var facts = cut.FindAll(".ph-fact");
        Assert.Contains("200+", facts[0].TextContent);
        Assert.DoesNotContain("+", facts[1].TextContent);
    }

    /// <summary>
    /// Absent is not zero: a queue whose feature is not built has no row. Four queues exist today, so four
    /// rows — a fifth, «0» row would claim someone looked.
    /// </summary>
    [Fact]
    public void OnlyQueuesThatExistTodayAreListed()
    {
        _client.Privacy = new PlatformQueueCount(Open: 1, Overdue: 0);
        _client.Leads = new PlatformQueueCount(Open: 1, Overdue: null);
        _client.Feedback = new PlatformQueueCount(Open: 1, Overdue: null);
        _client.StuckOutbox = new PlatformQueueCount(Open: 1, Overdue: null);

        var cut = RenderHome();

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".ph-dot").Count));
        var queueRows = cut.FindAll(".ph-rows")[0].QuerySelectorAll(".ph-row-item");
        Assert.Equal(4, queueRows.Length);
    }

    /// <summary>
    /// «Розділи» is the only door to the operability pages (#6930): <c>/platform/notifications</c> and
    /// <c>/platform/integrations</c> were real pages that nothing linked to, and the integrations spec
    /// recorded the gap for months. A section row that renders its resource key instead of a label would
    /// also pass a bare href check, so each row's text is asserted too.
    /// </summary>
    [Fact]
    public void SectionsList_LinksTheOperabilityPages_WithReadableLabels()
    {
        _client.Privacy = new PlatformQueueCount(Open: 0, Overdue: 0);
        _client.Leads = new PlatformQueueCount(Open: 0, Overdue: null);

        var cut = RenderHome();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ph-rows")));
        var sections = cut.FindAll(".ph-rows")[1].QuerySelectorAll("a.ph-row");

        foreach (var href in new[] { "/platform/notifications", "/platform/integrations", "/platform/metrics" })
        {
            var row = Assert.Single(sections, r => r.GetAttribute("href") == href);
            Assert.False(string.IsNullOrWhiteSpace(row.TextContent));
            Assert.DoesNotContain("Nav.Platform", row.TextContent);
        }
    }

    /// <summary>
    /// The feedback row links to its own queue and counts open messages — never «needs attention», because a
    /// message carries no deadline (spec: docs/ui/pages/platform/feedback/spec.md → Home page).
    /// </summary>
    [Fact]
    public void FeedbackRow_LinksToItsQueue_AndNeverNeedsAttention()
    {
        _client.Privacy = new PlatformQueueCount(Open: 0, Overdue: 0);
        _client.Leads = new PlatformQueueCount(Open: 0, Overdue: null);
        _client.Feedback = new PlatformQueueCount(Open: 4, Overdue: null);

        var cut = RenderHome();

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".ph-dot").Count));
        var row = Assert.Single(cut.FindAll("a.ph-row"), r => r.GetAttribute("href") == "/platform/feedback");
        Assert.Contains("4", row.TextContent);
        Assert.DoesNotContain("attention", row.QuerySelector(".ph-dot")!.ClassName);
    }

    /// <summary>
    /// A feedback count that could not be computed is unknown, not an empty queue, and does not hide the
    /// other two rows.
    /// </summary>
    [Fact]
    public void FeedbackCountThatCouldNotBeComputed_IsUnknown_NotAnEmptyQueue()
    {
        _client.Privacy = new PlatformQueueCount(Open: 2, Overdue: 0);
        _client.Leads = new PlatformQueueCount(Open: 1, Overdue: null);
        _client.Feedback = PlatformQueueCount.Unknown;

        var cut = RenderHome();

        cut.WaitForAssertion(() => Assert.Contains("unknown", cut.Markup));
        var queueLinks = cut.FindAll(".ph-rows")[0].QuerySelectorAll("a.ph-row");
        Assert.DoesNotContain(queueLinks, r => r.GetAttribute("href") == "/platform/feedback");
        Assert.Equal(3, queueLinks.Length);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderHome() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<PlatformHomePage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "danylo@example.com")], "test"))));

    private sealed class StubGate(bool allow) : IPlatformAdminGate
    {
        public Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask) => IsPlatformAdminAsync(authenticationStateTask);

        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(allow);
    }

    private sealed class FakeWorkQueueClient : IPlatformWorkQueueClient
    {
        public PlatformQueueCount Privacy { get; set; } = new(0, 0);
        public PlatformQueueCount Leads { get; set; } = new(0, null);
        public PlatformQueueCount Feedback { get; set; } = new(0, null);
        public PlatformQueueCount StuckOutbox { get; set; } = new(0, null);
        public int PrivacyCalls { get; private set; }
        public int LeadCalls { get; private set; }
        public int FeedbackCalls { get; private set; }
        public int StuckOutboxCalls { get; private set; }

        public Task<PlatformQueueCount> CountAppReviewsAsync(CancellationToken cancellationToken) => Task.FromResult(PlatformQueueCount.Unknown);

        public Task<PlatformQueueCount> CountPrivacyRequestsAsync(CancellationToken cancellationToken)
        {
            PrivacyCalls++;
            return Task.FromResult(Privacy);
        }

        public Task<PlatformQueueCount> CountConversionLeadsAsync(CancellationToken cancellationToken)
        {
            LeadCalls++;
            return Task.FromResult(Leads);
        }

        public Task<PlatformQueueCount> CountFeedbackAsync(CancellationToken cancellationToken)
        {
            FeedbackCalls++;
            return Task.FromResult(Feedback);
        }

        public Task<PlatformQueueCount> CountStuckOutboxMessagesAsync(CancellationToken cancellationToken)
        {
            StuckOutboxCalls++;
            return Task.FromResult(StuckOutbox);
        }
    }
}
