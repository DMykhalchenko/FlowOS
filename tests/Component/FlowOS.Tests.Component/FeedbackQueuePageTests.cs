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

    // Board PlatformFeedback: the chips narrow the queue by state and by what the sender called the message.
    [Fact]
    public void Chips_NarrowTheQueueByStateAndByType()
    {
        _client.Items.Add(Item("a bug", FeedbackSubmissionStatus.New, kind: FeedbackKind.Bug));
        _client.Items.Add(Item("an idea", FeedbackSubmissionStatus.InProgress, kind: FeedbackKind.Idea));
        _client.Items.Add(Item("a complaint", FeedbackSubmissionStatus.New, kind: FeedbackKind.Complaint));

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".fb-row-item").Count));

        Chip(cut, "New").Click();
        Assert.Equal(2, cut.FindAll(".fb-row-item").Count);

        Chip(cut, "In work").Click();
        Assert.Single(cut.FindAll(".fb-row-item"));

        Chip(cut, "Bugs").Click();
        Assert.Contains("a bug", Assert.Single(cut.FindAll(".fb-row-item")).TextContent);

        Chip(cut, "All").Click();
        Assert.Equal(3, cut.FindAll(".fb-row-item").Count);
    }

    private static AngleSharp.Dom.IElement Chip(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string label) =>
        cut.FindAll(".fb-chip").First(c => c.TextContent.Trim().StartsWith(label, StringComparison.Ordinal));

    // The row says what it is and where; the card says it again with the number, the screen and build, and the TraceId that finds it in the log.
    [Fact]
    public void ARowWithAContext_ShowsTypeAndScreenInTheList_AndTheFactsInTheCard()
    {
        _client.Items.Add(Item("money was taken", FeedbackSubmissionStatus.New, kind: FeedbackKind.Bug, screen: "Payment", traceId: "7f3a91c2"));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Bug · Payment", cut.Find(".fb-row-item .fb-what").TextContent));
        Assert.Contains("Bug · № 17", cut.Find(".plc .plc-eyebrow").TextContent);
        var facts = cut.FindAll(".fb-fact").Select(f => f.TextContent).ToList();
        Assert.Contains(facts, f => f.Contains("Payment") && f.Contains("0.5.0 · 6902912"));
        Assert.Contains(facts, f => f.Contains("7f3a91c2"));
    }

    [Fact]
    public void AMessageWithoutAContext_ShowsNeitherScreenNorTraceId()
    {
        _client.Items.Add(Item("old message", FeedbackSubmissionStatus.New));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));
        Assert.Single(cut.FindAll(".fb-fact"));
        Assert.Empty(cut.FindAll(".fb-what"));
    }

    // K-F1: a sender who asked for no reply gets no reply field and no key — the page does not offer what the aggregate would refuse.
    [Fact]
    public void ReplyField_IsOfferedByTheSendersChannel_AndNotWhenTheyAskedForNone()
    {
        _client.Items.Add(Item("answer me", FeedbackSubmissionStatus.New, channel: FeedbackReplyChannel.Telegram));
        _client.Items.Add(Item("do not answer", FeedbackSubmissionStatus.New, channel: FeedbackReplyChannel.None));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fb-row-item").Count));
        Assert.Contains("Telegram", cut.Find(".fb-reply-text").GetAttribute("placeholder"));

        cut.FindAll(".fb-row")[1].Click();

        Assert.Empty(cut.FindAll(".fb-reply-text"));
        Assert.NotEmpty(cut.FindAll(".fb-reply-none"));
    }

    [Fact]
    public void Reply_SendsTheTypedText_AndAnEmptyReplyShowsTheError()
    {
        var item = Item("answer me", FeedbackSubmissionStatus.New, channel: FeedbackReplyChannel.Email);
        _client.Items.Add(item);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));

        var key = cut.FindAll(".plc .fb-act").First(b => b.TextContent.Trim() == "Reply");
        Assert.False(key.HasAttribute("disabled"));

        // D45-V3: pressed with the reply empty (and the reason empty) the key sends nothing and the reason field shows its error.
        key.Click();
        Assert.Empty(_client.Replied);
        Assert.NotEmpty(cut.FindAll(".ffe"));

        cut.Find(".fb-reply-text").Input("Fixed in the next release");
        GiveReason(cut);
        cut.FindAll(".plc .fb-act").First(b => b.TextContent.Trim() == "Reply").Click();

        Assert.Equal((item.Id, "Fixed in the next release"), Assert.Single(_client.Replied));
    }

    // DEC-328 K-F2: the key is there only when the sender ticked, and gone once it was done.
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public void HandOverKey_IsOfferedOnlyWithTheTick_AndOnlyOnce(bool allowed, bool alreadyDone, bool expectedKey)
    {
        _client.Items.Add(Item("about your space", FeedbackSubmissionStatus.New, hasSpace: true, handOverAllowed: allowed, handedOver: alreadyDone));

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));

        var keys = cut.FindAll(".plc .fb-act").Select(b => b.TextContent.Trim()).ToList();
        Assert.Equal(expectedKey, keys.Contains("Hand over to the space"));
    }

    [Fact]
    public void HandOverKey_CallsTheClient_WithTheRow()
    {
        var item = Item("about your space", FeedbackSubmissionStatus.New, hasSpace: true, handOverAllowed: true);
        _client.Items.Add(item);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));

        GiveReason(cut);
        cut.FindAll(".plc .fb-act").First(b => b.TextContent.Trim() == "Hand over to the space").Click();

        Assert.Equal(item.Id, Assert.Single(_client.HandedOver));
    }

    [Fact]
    public void Start_CallsTheClient_AndTheRowStaysWithItsNewStatus()
    {
        var item = Item("fresh", FeedbackSubmissionStatus.New);
        _client.Items.Add(item);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));

        GiveReason(cut);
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

        GiveReason(cut);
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

        GiveReason(cut);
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
        Assert.Equal("«first message»", cut.Find(".plc .plc-title").TextContent);

        cut.FindAll(".fb-row")[1].Click();

        Assert.Equal("«second message»", cut.Find(".plc .plc-title").TextContent);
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

        GiveReason(cut);
        cut.FindAll(".fb-act")[1].Click();
        cut.Find(".fb-field").Input("#6931");
        GiveReason(cut);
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
        GiveReason(cut);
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
        GiveReason(cut);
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
        int? linkedIssue = null, FeedbackKind kind = FeedbackKind.Unspecified, string? screen = null, string? traceId = null,
        FeedbackReplyChannel channel = FeedbackReplyChannel.None, bool hasSpace = false, bool handOverAllowed = false, bool handedOver = false,
        bool replied = false) =>
        new(Guid.NewGuid(), name, email, message, status, Now.AddDays(-3), linkedIssue,
            17, kind, screen, "0.5.0+6902912fecc04eeb", traceId, channel, hasSpace, handOverAllowed, handedOver, replied);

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
        public Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask) => IsPlatformAdminAsync(authenticationStateTask);

        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(allow);
    }

    [Fact]
    public void WithoutAReason_EveryKeyThatChangesTheMessage_IsActive_ShowsTheError_AndTheReasonTravelsWithTheAction()
    {
        var item = Item("fresh", FeedbackSubmissionStatus.New, hasSpace: true, handOverAllowed: true, channel: FeedbackReplyChannel.Email);
        _client.Items.Add(item);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fb-row-item")));
        cut.Find(".fb-reply-text").Input("Fixed in the next release");

        string[] keys = ["Reply", "Hand over to the space", "Take on", "Resolved"];
        foreach (var key in keys)
        {
            Assert.False(cut.FindAll(".plc .fb-act").First(b => b.TextContent.Trim() == key).HasAttribute("disabled"), key);
            cut.FindAll(".plc .fb-act").First(b => b.TextContent.Trim() == key).Click();
            Assert.Single(cut.FindAll(".ffe"));
            Assert.Equal("true", cut.Find(".fb-reason-in").GetAttribute("aria-invalid"));
        }

        Assert.Empty(_client.Reasons);
        GiveReason(cut);
        Assert.Empty(cut.FindAll(".ffe"));
        cut.FindAll(".plc .fb-act").First(b => b.TextContent.Trim() == "Take on").Click();
        cut.WaitForAssertion(() => Assert.Equal(["the reason for the audit"], _client.Reasons));
    }

    // DEC-306: every key that changes a message waits for the reason; this is the operator typing it.
    private static void GiveReason(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.Find(".fb-reason-in").Input("the reason for the audit");

    private sealed class FakeFeedbackAdminClient : IFeedbackAdminClient
    {
        public List<FeedbackQueueItem> Items { get; } = [];
        public List<Guid> Started { get; } = [];
        public List<string> Reasons { get; } = [];
        public List<(Guid Id, OperatorContext Operator)> Resolved { get; } = [];
        public List<(Guid Id, int? Number, OperatorContext Operator)> Linked { get; } = [];
        public FeedbackResult StartResult { get; set; } = FeedbackResult.Ok();
        public int GetCalls { get; private set; }

        public Task<IReadOnlyList<FeedbackQueueItem>> GetOpenAsync(CancellationToken cancellationToken)
        {
            GetCalls++;
            return Task.FromResult<IReadOnlyList<FeedbackQueueItem>>([.. Items]);
        }

        public Task<FeedbackResult> StartAsync(Guid submissionId, OperatorContext @operator, string reason, CancellationToken cancellationToken)
        {
            Reasons.Add(reason);
            Started.Add(submissionId);
            if (StartResult.Success)
            {
                var i = Items.FindIndex(x => x.Id == submissionId);
                Items[i] = Items[i] with { Status = FeedbackSubmissionStatus.InProgress };
            }

            return Task.FromResult(StartResult);
        }

        public List<Guid> HandedOver { get; } = [];

        public Task<FeedbackResult> HandOverAsync(Guid submissionId, OperatorContext @operator, string reason, CancellationToken cancellationToken)
        {
            Reasons.Add(reason);
            HandedOver.Add(submissionId);
            return Task.FromResult(FeedbackResult.Ok());
        }

        public List<(Guid Id, string? Text)> Replied { get; } = [];

        public Task<FeedbackResult> ReplyAsync(Guid submissionId, string? text, OperatorContext @operator, string reason, CancellationToken cancellationToken)
        {
            Reasons.Add(reason);
            Replied.Add((submissionId, text));
            return Task.FromResult(FeedbackResult.Ok());
        }

        public Task<FeedbackResult> LinkIssueAsync(
            Guid submissionId, int? issueNumber, OperatorContext @operator, string reason, CancellationToken cancellationToken)
        {
            Reasons.Add(reason);
            Linked.Add((submissionId, issueNumber, @operator));
            var i = Items.FindIndex(x => x.Id == submissionId);
            Items[i] = Items[i] with { LinkedIssueNumber = issueNumber };
            return Task.FromResult(FeedbackResult.Ok());
        }

        public Task<FeedbackResult> ResolveAsync(Guid submissionId, OperatorContext @operator, string reason, CancellationToken cancellationToken)
        {
            Reasons.Add(reason);
            Resolved.Add((submissionId, @operator));
            Items.RemoveAll(x => x.Id == submissionId);
            return Task.FromResult(FeedbackResult.Ok());
        }
    }
}
