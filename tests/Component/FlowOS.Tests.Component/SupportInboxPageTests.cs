using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Platform.Feedback;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// «Звернення» (D52-X41, boards PlatformInbox, PlatformInboxPerson, PlatformInboxPersonTask): the operator's queue of support threads. What a screenshot cannot
/// assert: that a non-admin is refused before anything is read, that every act waits for a reason and carries the signed-in operator, and that a refusal reads as a message.
/// </summary>
public sealed class SupportInboxPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2099, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private const string Reason = "Відповідь на питання простору";

    private readonly FakeInbox _client = new();
    private readonly Guid _actorId = Guid.NewGuid();

    public SupportInboxPageTests()
    {
        Services.AddSingleton<ISupportInboxAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(new StubGate(true));
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
    }

    private static SupportInboxItem Row(string name, SupportThreadState state, string last = "Питання", bool fromPlatform = false, ConversationPartyKind kind = ConversationPartyKind.Person, int? task = null) =>
        new(Guid.NewGuid(), new SupportCounterpart(kind, Guid.NewGuid(), name), state, last, Now.AddMinutes(-12), fromPlatform, task);

    private SupportThreadDetail Detail(SupportInboxItem row, params SupportThreadLine[] lines) =>
        new(row.Id, row.Who, row.State, row.TaskNumber, lines);

    private static SupportThreadLine Line(string text, bool fromPlatform, string? author) => new(Now.AddMinutes(-30), fromPlatform, author, text);

    private void Seed(SupportInboxItem row, params SupportThreadLine[] lines)
    {
        _client.Items.Add(row);
        _client.Threads[row.Id] = Detail(row, lines);
    }

    [Fact]
    public void NonPlatformAdmin_IsRefused_AndNothingIsRead()
    {
        Services.AddSingleton<IPlatformAdminGate>(new StubGate(false));
        Seed(Row("Ірина С.", SupportThreadState.New));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("si-state", cut.Markup));
        Assert.Empty(cut.FindAll(".si-row-item"));
        Assert.DoesNotContain("Ірина", cut.Markup);
        Assert.Equal(0, _client.InboxCalls);
    }

    [Fact]
    public void AnEmptyQueue_IsTheGoodState_WithNoKeys()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("No requests", cut.Markup));
        Assert.Empty(cut.FindAll(".si-row-item"));
        Assert.Empty(cut.FindAll(".si-act"));
    }

    [Fact]
    public void ARow_NamesWhoItIs_ItsState_AndWhoWroteLast()
    {
        Seed(Row("Ірина С.", SupportThreadState.New, "Запис заняття"));
        Seed(Row("Синтез", SupportThreadState.Answered, "Виплата завтра", fromPlatform: true, kind: ConversationPartyKind.Space));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".si-row-item").Count));
        var rows = cut.FindAll(".si-row");
        Assert.Contains("Ірина С.", rows[0].TextContent);
        Assert.Contains("person", rows[0].TextContent);
        Assert.Contains("new", rows[0].TextContent);
        Assert.Contains("Синтез", rows[1].TextContent);
        Assert.Contains("space", rows[1].TextContent);
        Assert.Contains("answered", rows[1].TextContent);
        Assert.Contains("You: “Виплата завтра”", rows[1].TextContent);
    }

    [Fact]
    public void TheChips_CarryTheCounters_AndAPressedChipAsksForItsFilter_AndASecondPressReturnsToTheOpenQueue()
    {
        _client.NewCount = 2;
        _client.WaitingCount = 1;
        Seed(Row("Ірина С.", SupportThreadState.New));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".si-row-item")));
        Assert.Equal("New 2", Chip(cut, "New").TextContent.Trim());
        Assert.Equal("Waiting for an answer 1", Chip(cut, "Waiting").TextContent.Trim());

        Chip(cut, "Spaces").Click();
        Assert.Equal(SupportInboxFilter.Spaces, _client.LastFilter);
        Assert.Equal("true", Chip(cut, "Spaces").GetAttribute("aria-pressed"));

        Chip(cut, "Spaces").Click();
        Assert.Equal(SupportInboxFilter.Open, _client.LastFilter);
    }

    [Fact]
    public void TheFirstThread_IsOpen_WithItsMessagesAndTheOperatorsName()
    {
        var row = Row("Синтез", SupportThreadState.Waiting, kind: ConversationPartyKind.Space);
        Seed(row, Line("Не можу додати учасника", false, "Олена К."), Line("Кнопка вже є", true, "Данило"));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".si-line").Count));
        Assert.Contains("Не можу додати учасника", cut.Find(".si-line").TextContent);
        Assert.Contains("Олена К.", cut.Find(".si-line").TextContent);
        var operatorLine = cut.Find(".si-line-op");
        Assert.Contains("Данило · FlowOS Support", operatorLine.TextContent);
        Assert.Contains("the space’s owner and administrators see it", cut.Markup);
    }

    // #14135, board PlatformInboxReport: the row quotes the message, the card names whom the complaint is about and opens that one message.
    [Fact]
    public void AComplaint_ShowsTheReasonWhomItIsAbout_AndTheOneMessage()
    {
        var row = Row("Учень К.", SupportThreadState.New) with { LastIsReport = true, ReportedText = "Ще раз запізнишся, пожалкуєш." };
        Seed(row, Line("Скарга на повідомлення · Погрози", false, "Учень К."));
        var about = new SupportCounterpart(ConversationPartyKind.Person, Guid.NewGuid(), "Марія Бондар");
        _client.Threads[row.Id] = _client.Threads[row.Id] with { Complaint = new SupportThreadComplaint(MessageReportReason.Threat, about, true, "Ще раз запізнишся, пожалкуєш.", Now.AddHours(-2)) };

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".si-reported")));
        Assert.Contains("Complaint: “Ще раз запізнишся, пожалкуєш.”", cut.Find(".si-row").TextContent);
        Assert.Contains("complaint about a message", cut.Find(".si-row").TextContent);
        Assert.StartsWith("Complaint · new", cut.Find(".plc-eyebrow-alert").TextContent);
        Assert.Contains(cut.FindAll(".si-fact"), f => f.TextContent.Contains("Threats · Марія Бондар") && f.TextContent.Contains("a conversation of two people"));
        Assert.Contains("Message · Марія Бондар", cut.Find(".si-reported").TextContent);
        Assert.Contains("only this message of the conversation is open", cut.Find(".si-reported").TextContent);
        Assert.Contains("does not open a conversation between two people", cut.Find(".si-note").TextContent);
    }

    [Fact]
    public void AComplaintAboutThePerson_HasNoMessage_AndAnErasedOneSaysSo_AndAnAnsweredOneIsAnOrdinaryCard()
    {
        var row = Row("Учень К.", SupportThreadState.Answered, "Перевіряємо", fromPlatform: true);
        Seed(row, Line("Скарга · Спам", false, "Учень К."));
        var space = new SupportCounterpart(ConversationPartyKind.Space, Guid.NewGuid(), "Синтез");
        _client.Threads[row.Id] = _client.Threads[row.Id] with { Complaint = new SupportThreadComplaint(MessageReportReason.Spam, space, false, null, Now.AddHours(-2)) };

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".si-fact"), f => f.TextContent.Contains("Spam · Синтез") && f.TextContent.Contains("a conversation with a space")));
        Assert.Empty(cut.FindAll(".si-reported"));
        Assert.Empty(cut.FindAll(".plc-eyebrow-alert"));

        _client.Threads[row.Id] = _client.Threads[row.Id] with { Complaint = new SupportThreadComplaint(MessageReportReason.Spam, space, true, null, Now.AddHours(-2)) };
        var erased = RenderPage();
        erased.WaitForAssertion(() => Assert.Contains("The message has been deleted.", erased.Find(".si-reported").TextContent));
    }

    [Fact]
    public void TheKeys_AreActiveWithoutAReason_ShowTheErrorUnderTheField_AndAReplyCarriesTheReasonTheTextAndTheSignedInOperator()
    {
        var row = Row("Ірина С.", SupportThreadState.New);
        Seed(row, Line("Питання", false, "Ірина С."));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".plc .si-act")));

        cut.Find(".si-reply-text").Input("Оновлення — у четвер");
        Assert.All(cut.FindAll(".plc .si-act").Where(b => b.TextContent.Trim() is "Reply" or "Close"), b => Assert.False(b.HasAttribute("disabled")));

        // D45-V3: pressed without the reason, the key sends nothing and the error stands under the reason field.
        cut.FindAll(".plc .si-act").First(b => b.TextContent.Trim() == "Close").Click();
        Assert.Empty(_client.Acts);
        Assert.Single(cut.FindAll(".ffe"));
        Assert.Equal("true", cut.Find(".si-reason-in").GetAttribute("aria-invalid"));

        cut.Find(".si-reason-in").Input(Reason);
        var reply = cut.FindAll(".plc .si-act").First(b => b.TextContent.Trim() == "Reply");
        Assert.False(reply.HasAttribute("disabled"));
        reply.Click();

        var call = Assert.Single(_client.Acts);
        Assert.Equal(("reply", row.Id, "Оновлення — у четвер", Reason), (call.Kind, call.Id, call.Text, call.Reason));
        Assert.Equal(_actorId, call.Operator.Actor.Value);
    }

    [Fact]
    public void ACloseCarriesTheReason_AndAClosedThreadOffersNoCloseKey()
    {
        var row = Row("Ірина С.", SupportThreadState.Answered);
        Seed(row, Line("Питання", false, "Ірина С."));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".plc .si-act")));

        cut.Find(".si-reason-in").Input(Reason);
        cut.FindAll(".plc .si-act").First(b => b.TextContent.Trim() == "Close").Click();

        Assert.Equal(("close", row.Id, Reason), (_client.Acts[0].Kind, _client.Acts[0].Id, _client.Acts[0].Reason));

        var closed = Row("Закрита", SupportThreadState.Closed);
        _client.Items.Clear();
        Seed(closed, Line("Питання", false, "Закрита"));
        var again = RenderPage();
        again.WaitForAssertion(() => Assert.NotEmpty(again.FindAll(".plc .si-act")));
        Assert.DoesNotContain(again.FindAll(".plc .si-act"), b => b.TextContent.Trim() == "Close");
    }

    [Fact]
    public void TheTask_IsEnteredByNumber_RefusesWhatIsNotANumber_AndAfterwardsReadsAsALink()
    {
        var row = Row("Ірина С.", SupportThreadState.New);
        Seed(row, Line("Баг", false, "Ірина С."));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".plc .si-act")));

        cut.FindAll(".plc .si-act").First(b => b.TextContent.Trim() == "Make a task").Click();
        cut.Find(".si-reason-in").Input(Reason);
        cut.Find(".si-field").Input("abc");
        cut.FindAll(".si-issue .si-act").First(b => b.TextContent.Trim() == "Save").Click();
        Assert.Contains("The task number is a positive whole number.", cut.Markup);
        Assert.Empty(_client.Acts);

        cut.Find(".si-field").Input("#11999");
        cut.FindAll(".si-issue .si-act").First(b => b.TextContent.Trim() == "Save").Click();

        var call = Assert.Single(_client.Acts);
        Assert.Equal(("link", row.Id, 11999), (call.Kind, call.Id, call.Number));
        cut.WaitForAssertion(() => Assert.Contains("FlowOS#11999", cut.Find(".si-issue-link").TextContent));
        Assert.Contains("/issues/11999", cut.Find(".si-issue-link").GetAttribute("href"));
        Assert.DoesNotContain(cut.FindAll(".plc .si-act"), b => b.TextContent.Trim() == "Make a task");
    }

    [Fact]
    public void ARefusedAct_ReadsAsItsMessage_AndLeavesTheReasonInPlace()
    {
        var row = Row("Ірина С.", SupportThreadState.New);
        Seed(row, Line("Питання", false, "Ірина С."));
        _client.NextError = "conversations.participant_deleted";
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".plc .si-act")));

        cut.Find(".si-reason-in").Input(Reason);
        cut.FindAll(".plc .si-act").First(b => b.TextContent.Trim() == "Close").Click();

        Assert.Contains("read-only", cut.Find("[role=alert]").TextContent);
        Assert.Equal(Reason, cut.Find(".si-reason-in").GetAttribute("value"));
    }

    // Board PlatformInboxPerson: a thread that began as a report shows the report's type and screen with the build and TraceId, and where the hand-over to a space stands.
    [Fact]
    public void AThreadThatBeganAsAReport_ShowsTheReport_AndOffersTheHandOverOnlyByTheSendersTickAndOnce()
    {
        var row = Row("Ірина С.", SupportThreadState.New);
        var detail = Detail(row, Line("Помилка · гроші списались", false, "Ірина С."));
        var report = new SupportThreadFeedback(FlowOS.Modules.Platform.Domain.Feedback.FeedbackKind.Bug, "Оплата заняття", "2026.10.12+abc", "7f3a-91c2", HasSpace: true, HandOverAllowed: true, HandedOver: false);
        _client.Items.Add(row);
        _client.Threads[row.Id] = detail with { Feedback = report };

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".plc .si-act")));

        Assert.Contains("Bug · Оплата заняття", cut.Markup.Replace("Помилка", "Bug"));
        Assert.Contains("2026.10.12", cut.Markup);
        Assert.Contains("7f3a-91c2", cut.Markup);
        Assert.DoesNotContain("+abc", cut.Markup);
        Assert.Contains("allowed by the tick", cut.Markup, StringComparison.OrdinalIgnoreCase);
        var key = cut.FindAll(".plc .si-act").First(b => b.TextContent.Trim() == "Pass on to the space");
        Assert.False(key.HasAttribute("disabled"));
        key.Click();
        Assert.Empty(_client.Acts);
        Assert.Single(cut.FindAll(".ffe"));

        cut.Find(".si-reason-in").Input(Reason);
        cut.FindAll(".plc .si-act").First(b => b.TextContent.Trim() == "Pass on to the space").Click();

        var call = Assert.Single(_client.Acts);
        Assert.Equal(("handover", row.Id, Reason), (call.Kind, call.Id, call.Reason));
        Assert.Equal(_actorId, call.Operator.Actor.Value);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void TheHandOverKey_IsAbsent_WithoutASpaceWithoutTheTickOrOnceItWasPassedOn(bool hasSpace, bool allowed, bool handedOver)
    {
        var row = Row("Ірина С.", SupportThreadState.New);
        _client.Items.Add(row);
        _client.Threads[row.Id] = Detail(row, Line("Питання", false, "Ірина С."))
            with
        { Feedback = new SupportThreadFeedback(FlowOS.Modules.Platform.Domain.Feedback.FeedbackKind.Bug, "Оплата", null, null, hasSpace, allowed, handedOver) };

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".plc .si-act")));

        Assert.DoesNotContain(cut.FindAll(".plc .si-act"), b => b.TextContent.Trim() == "Pass on to the space");
    }

    [Fact]
    public void TheEarlierFeedbackRow_IsThere_OnlyWhileAnOldFeedbackIsOpen()
    {
        Seed(Row("Ірина С.", SupportThreadState.New));
        _client.LegacyOpen = 3;
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".si-legacy")));
        Assert.Contains("Feedback before 26.11 · 3 open", cut.Find(".si-legacy").TextContent);
        Assert.Equal("/platform/feedback/legacy", cut.Find(".si-legacy").GetAttribute("href"));

        _client.LegacyOpen = 0;
        var none = RenderPage();
        none.WaitForAssertion(() => Assert.Single(none.FindAll(".si-row-item")));
        Assert.Empty(none.FindAll(".si-legacy"));
    }

    private static AngleSharp.Dom.IElement Chip(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string label) =>
        cut.FindAll(".si-chip").First(c => c.TextContent.Trim().StartsWith(label, StringComparison.Ordinal));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<SupportInboxPage>());

    private Task<AuthenticationState> AuthState() => Task.FromResult(new AuthenticationState(
        new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, _actorId.ToString())],
            "test"))));

    private sealed class StubGate(bool allow) : IPlatformAdminGate
    {
        public Task<bool> IsPlatformLegalAsync(Task<AuthenticationState>? authenticationStateTask) => IsPlatformAdminAsync(authenticationStateTask);

        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask) => Task.FromResult(allow);
    }

    private sealed record Act(string Kind, Guid Id, string? Text, string Reason, int? Number, OperatorContext Operator);

    private sealed class FakeInbox : ISupportInboxAdminClient
    {
        public List<SupportInboxItem> Items { get; } = [];

        public Dictionary<Guid, SupportThreadDetail> Threads { get; } = [];

        public List<Act> Acts { get; } = [];

        public int InboxCalls { get; private set; }

        public SupportInboxFilter LastFilter { get; private set; }

        public int NewCount { get; set; }

        public int WaitingCount { get; set; }

        public int LegacyOpen { get; set; }

        public string? NextError { get; set; }

        public Task<SupportInbox> GetInboxAsync(SupportInboxFilter filter, CancellationToken cancellationToken)
        {
            InboxCalls++;
            LastFilter = filter;
            return Task.FromResult(new SupportInbox([.. Items], NewCount, WaitingCount, LegacyOpen));
        }

        public Task<SupportThreadDetail?> GetThreadAsync(Guid conversationId, CancellationToken cancellationToken) =>
            Task.FromResult(Threads.GetValueOrDefault(conversationId));

        public Task<string?> GetOperatorFirstNameAsync(PlatformActorId @operator, CancellationToken cancellationToken) => Task.FromResult<string?>("Данило");

        public Task<FeedbackResult> ReplyAsync(Guid id, string? text, OperatorContext op, string reason, CancellationToken ct) => Record("reply", id, text, reason, null, op);

        public Task<FeedbackResult> CloseAsync(Guid id, OperatorContext op, string reason, CancellationToken ct) => Record("close", id, null, reason, null, op);

        public Task<FeedbackResult> LinkTaskAsync(Guid id, int? number, OperatorContext op, string reason, CancellationToken ct) => Record("link", id, null, reason, number, op);

        public Task<FeedbackResult> HandOverAsync(Guid id, OperatorContext op, string reason, CancellationToken ct) => Record("handover", id, null, reason, null, op);

        private Task<FeedbackResult> Record(string kind, Guid id, string? text, string reason, int? number, OperatorContext op)
        {
            Acts.Add(new Act(kind, id, text, reason, number, op));
            if (NextError is { } error)
            {
                NextError = null;
                return Task.FromResult(FeedbackResult.Fail(error));
            }

            if (kind == "link")
                Threads[id] = Threads[id] with { TaskNumber = number };
            return Task.FromResult(FeedbackResult.Ok());
        }
    }
}
