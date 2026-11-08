using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Web.Components.Pages.Platform.Feedback;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The feedback queue (#5981), against its canon spec (<c>docs/ui/pages/platform/feedback/spec.md</c>).
/// </summary>
/// <remarks>
/// What a screenshot cannot assert: that a non-admin is refused BEFORE any message is read, that Resolve
/// carries the signed-in operator's context, and that a refused transition surfaces as a message rather than
/// a silent overwrite.
/// </remarks>
public sealed class FeedbackQueuePageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly FakeFeedbackAdminClient _client = new();
    private readonly Guid _actorId = Guid.NewGuid();

    public FeedbackQueuePageTests()
    {
        Services.AddSingleton<IFeedbackAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(new StubGate(true));
    }

    [Fact]
    public void NonPlatformAdmin_IsRefused_AndNoMessageIsEverRead()
    {
        Services.AddSingleton<IPlatformAdminGate>(new StubGate(false));
        _client.Items.Add(Item("private message", FeedbackSubmissionStatus.New));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("fb-state", cut.Markup));
        Assert.Empty(cut.FindAll(".fb-row-item"));
        Assert.DoesNotContain("private message", cut.Markup);
        // The gate runs before the data call, not merely before the render — so nothing was read.
        Assert.Equal(0, _client.GetCalls);
    }

    [Fact]
    public void EmptyQueue_IsTheGoodState_WithNoAction()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("fb-state", cut.Markup));
        Assert.Empty(cut.FindAll(".fb-row-item"));
        Assert.Empty(cut.FindAll(".fb-act"));
    }

    [Fact]
    public void NewRow_OffersTakeIntoWorkAndResolve_AndInProgressRow_OffersOnlyResolve()
    {
        _client.Items.Add(Item("fresh", FeedbackSubmissionStatus.New));
        _client.Items.Add(Item("underway", FeedbackSubmissionStatus.InProgress));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fb-row-item").Count));
        // The card shows the first row; the trailing key is the issue link (#6969), not a status action.
        Assert.Equal(3, cut.FindAll(".plc .fb-act").Count);

        cut.FindAll(".fb-row")[1].Click();

        Assert.Equal(2, cut.FindAll(".plc .fb-act").Count);
        Assert.Contains("fb-act-primary", cut.Find(".plc .fb-act").ClassName);
    }

    // D37-F1: a message with an issue linked is «у плані» — it is not called «в роботі», and it cannot be taken into work again.
    [Fact]
    public void PlannedRow_ReadsAsPlanned_AndOffersOnlyResolve()
    {
        _client.Items.Add(Item("on the plan", FeedbackSubmissionStatus.Planned));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));
        Assert.Equal("Planned", cut.Find(".fb-row-item .fb-status-wip").TextContent.Trim());
        Assert.DoesNotContain("In progress", cut.Find(".fb-row-item").TextContent);
        // Resolve and the issue link — the «Take into work» key is not offered.
        Assert.Equal(2, cut.FindAll(".plc .fb-act").Count);
    }

    [Fact]
    public void Start_CallsTheClient_AndTheRowStaysWithItsNewStatus()
    {
        var item = Item("fresh", FeedbackSubmissionStatus.New);
        _client.Items.Add(item);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));

        cut.Find(".fb-act-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains(item.Id, _client.Started));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));
        // Resolve, plus the issue-link key (#6969) — Start is gone.
        Assert.Equal(2, cut.FindAll(".plc .fb-act").Count);
    }

    [Fact]
    public void Resolve_CarriesTheSignedInOperatorsContext_AndTheRowLeavesTheList()
    {
        var item = Item("fresh", FeedbackSubmissionStatus.New);
        _client.Items.Add(item);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));

        cut.FindAll(".fb-act")[1].Click();

        cut.WaitForAssertion(() =>
        {
            var resolved = Assert.Single(_client.Resolved);
            Assert.Equal(item.Id, resolved.Id);
            // The CORRECT operator, not merely a non-null one — OperatorContextFactory derives it from the
            // signed-in principal's own claim (ClaimTypes.NameIdentifier), never from a caller-supplied
            // value; OperatorContextFactoryTests covers that derivation in isolation, this covers that the
            // page actually passes what the factory produced through to the client.
            Assert.Equal(_actorId, resolved.Operator.Actor.Value);
        });
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fb-row-item")));
    }

    [Fact]
    public void RefusedTransition_ShowsAMessage_AndDoesNotPretendItWorked()
    {
        var item = Item("fresh", FeedbackSubmissionStatus.New);
        _client.Items.Add(item);
        _client.StartResult = FeedbackResult.Fail("feedback.invalid_transition");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));

        cut.Find(".fb-act-primary").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.DoesNotContain("feedback.invalid_transition", cut.Markup);
    }

    [Fact]
    public void Sender_ShowsNameAndMaskedEmail_OrAnonymousWhenNeitherWasGiven()
    {
        _client.Items.Add(Item("with contact", FeedbackSubmissionStatus.New, "Оксана", "oksana@example.com"));
        _client.Items.Add(Item("no contact", FeedbackSubmissionStatus.New, null, null));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fb-who").Count));
        var senders = cut.FindAll(".fb-who").Select(e => e.TextContent).ToList();
        Assert.Contains("Оксана · o•••@example.com", senders);
        Assert.DoesNotContain("oksana@example.com", cut.Markup);
        Assert.DoesNotContain(senders, s => s.Trim().Length == 0);
    }

    [Fact]
    public void LongMessage_IsShownCutInTheList_AndWholeInTheCard()
    {
        var longMessage = string.Join(' ', Enumerable.Repeat("слово", 120));
        _client.Items.Add(Item(longMessage, FeedbackSubmissionStatus.New));
        _client.Items.Add(Item("short", FeedbackSubmissionStatus.New));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fb-row-item").Count));
        var rows = cut.FindAll(".fb-row-item");
        var shown = rows[0].QuerySelector(".fb-msg")!.TextContent;
        Assert.EndsWith("…", shown);
        Assert.True(shown.Length <= 241, $"cut text is {shown.Length} characters");
        Assert.Equal("short", rows[1].QuerySelector(".fb-msg")!.TextContent);
        // The card is where the whole message is read; there is no «show all» key any more.
        Assert.Equal(longMessage, cut.Find(".plc .fb-card-msg").TextContent);
        Assert.Empty(cut.FindAll(".fb-more:not(.fb-issue .fb-more)"));
    }

    /// <summary>The list cut is decided by the text, not by the rendered width: five short lines are cut, four are not.</summary>
    [Fact]
    public void Cut_IsDecidedByTheText_NotByTheRenderedWidth()
    {
        _client.Items.Add(Item("a\nb\nc\nd\ne", FeedbackSubmissionStatus.New));
        _client.Items.Add(Item("a\nb\nc\nd", FeedbackSubmissionStatus.New));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fb-row-item").Count));
        var rows = cut.FindAll(".fb-row-item");
        Assert.Equal("a\nb\nc\nd…", rows[0].QuerySelector(".fb-msg")!.TextContent);
        Assert.Equal("a\nb\nc\nd", rows[1].QuerySelector(".fb-msg")!.TextContent);
    }

    [Fact]
    public void PickingARow_ShowsItsMessageInTheCard_AndMarksTheRow()
    {
        _client.Items.Add(Item("first message", FeedbackSubmissionStatus.New));
        _client.Items.Add(Item("second message", FeedbackSubmissionStatus.New));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fb-row-item").Count));
        Assert.Equal("first message", cut.Find(".plc .fb-card-msg").TextContent);

        cut.FindAll(".fb-row")[1].Click();

        Assert.Equal("second message", cut.Find(".plc .fb-card-msg").TextContent);
        Assert.Contains("fb-row-on", cut.FindAll(".fb-row")[1].ClassName);
        Assert.Contains("pls--picked", cut.Find(".pls").ClassName);
    }

    [Fact]
    public void UnlinkedRow_OffersTheLinkKey_AndLinkedRowShowsTheIssueAndChange()
    {
        _client.Items.Add(Item("unlinked", FeedbackSubmissionStatus.New));
        _client.Items.Add(Item("linked", FeedbackSubmissionStatus.InProgress, linkedIssue: 6931));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fb-row-item").Count));
        Assert.Empty(cut.FindAll(".plc .fb-issue"));
        Assert.Equal(3, cut.FindAll(".plc .fb-act").Count);

        cut.FindAll(".fb-row")[1].Click();

        var link = Assert.Single(cut.FindAll(".plc .fb-issue-link"));
        Assert.Equal("https://github.com/DMykhalchenko/FlowOS/issues/6931", link.GetAttribute("href"));
        Assert.Contains("6931", link.TextContent);
        Assert.Single(cut.FindAll(".plc .fb-issue .fb-more"));
        Assert.Single(cut.FindAll(".plc .fb-act"));
    }

    [Fact]
    public void SavingAnIssueNumber_CarriesTheNumberAndTheOperator_AndShowsTheLink()
    {
        var item = Item("needs a fix", FeedbackSubmissionStatus.InProgress);
        _client.Items.Add(item);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));

        cut.FindAll(".fb-act")[1].Click();
        cut.Find(".fb-field").Input("#6931");
        cut.FindAll(".fb-issue .fb-act")[0].Click();

        cut.WaitForAssertion(() =>
        {
            var linked = Assert.Single(_client.Linked);
            Assert.Equal((item.Id, (int?)6931), (linked.Id, linked.Number));
            Assert.Equal(_actorId, linked.Operator.Actor.Value);
        });
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-issue-link")));
        Assert.Empty(cut.FindAll(".fb-field"));
    }

    [Fact]
    public void AnEmptySave_ClearsTheLink()
    {
        _client.Items.Add(Item("was linked", FeedbackSubmissionStatus.New, linkedIssue: 12));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-issue-link")));

        cut.Find(".fb-issue .fb-more").Click();
        Assert.Equal("12", cut.Find(".fb-field").GetAttribute("value"));
        cut.Find(".fb-field").Input(string.Empty);
        cut.FindAll(".fb-issue .fb-act")[0].Click();

        cut.WaitForAssertion(() => Assert.Null(Assert.Single(_client.Linked).Number));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fb-issue-link")));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("12.5")]
    public void ANonNumber_IsRefusedOnThePage_AndNothingIsSent(string draft)
    {
        _client.Items.Add(Item("fresh", FeedbackSubmissionStatus.New));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));

        cut.FindAll(".fb-act")[2].Click();
        cut.Find(".fb-field").Input(draft);
        cut.FindAll(".fb-issue .fb-act")[0].Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.Empty(_client.Linked);
        Assert.NotEmpty(cut.FindAll(".fb-field"));
    }

    [Fact]
    public void Cancel_LeavesTheRowAsItWas()
    {
        _client.Items.Add(Item("fresh", FeedbackSubmissionStatus.New));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));

        cut.FindAll(".fb-act")[2].Click();
        cut.FindAll(".fb-issue .fb-act")[1].Click();

        Assert.Empty(cut.FindAll(".fb-field"));
        Assert.Empty(_client.Linked);
        Assert.Equal(3, cut.FindAll(".fb-act").Count);
    }

    private static FeedbackQueueItem Item(
        string message, FeedbackSubmissionStatus status, string? name = "Margaret", string? email = "you@example.com",
        int? linkedIssue = null) =>
        new(Guid.NewGuid(), name, email, message, status, Now.AddDays(-3), linkedIssue);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<FeedbackQueuePage>());

    private Task<AuthenticationState> AuthState() => Task.FromResult(new AuthenticationState(
        new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, _actorId.ToString())],
            "test"))));

    private sealed class StubGate(bool allow) : IPlatformAdminGate
    {
        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(allow);
    }

    private sealed class FakeFeedbackAdminClient : IFeedbackAdminClient
    {
        public List<FeedbackQueueItem> Items { get; } = [];
        public List<Guid> Started { get; } = [];
        public List<(Guid Id, OperatorContext Operator)> Resolved { get; } = [];
        public List<(Guid Id, int? Number, OperatorContext Operator)> Linked { get; } = [];
        public FeedbackResult StartResult { get; set; } = FeedbackResult.Ok();
        public int GetCalls { get; private set; }

        public Task<IReadOnlyList<FeedbackQueueItem>> GetOpenAsync(CancellationToken cancellationToken)
        {
            GetCalls++;
            return Task.FromResult<IReadOnlyList<FeedbackQueueItem>>([.. Items]);
        }

        public Task<FeedbackResult> StartAsync(Guid submissionId, OperatorContext @operator, CancellationToken cancellationToken)
        {
            Started.Add(submissionId);
            if (StartResult.Success)
            {
                var i = Items.FindIndex(x => x.Id == submissionId);
                Items[i] = Items[i] with { Status = FeedbackSubmissionStatus.InProgress };
            }

            return Task.FromResult(StartResult);
        }

        public List<Guid> HandedOver { get; } = [];

        public Task<FeedbackResult> HandOverAsync(Guid submissionId, OperatorContext @operator, CancellationToken cancellationToken)
        {
            HandedOver.Add(submissionId);
            return Task.FromResult(FeedbackResult.Ok());
        }

        public List<(Guid Id, string? Text)> Replied { get; } = [];

        public Task<FeedbackResult> ReplyAsync(Guid submissionId, string? text, OperatorContext @operator, CancellationToken cancellationToken)
        {
            Replied.Add((submissionId, text));
            return Task.FromResult(FeedbackResult.Ok());
        }

        public Task<FeedbackResult> LinkIssueAsync(
            Guid submissionId, int? issueNumber, OperatorContext @operator, CancellationToken cancellationToken)
        {
            Linked.Add((submissionId, issueNumber, @operator));
            var i = Items.FindIndex(x => x.Id == submissionId);
            Items[i] = Items[i] with { LinkedIssueNumber = issueNumber };
            return Task.FromResult(FeedbackResult.Ok());
        }

        public Task<FeedbackResult> ResolveAsync(Guid submissionId, OperatorContext @operator, CancellationToken cancellationToken)
        {
            Resolved.Add((submissionId, @operator));
            Items.RemoveAll(x => x.Id == submissionId);
            return Task.FromResult(FeedbackResult.Ok());
        }
    }
}
