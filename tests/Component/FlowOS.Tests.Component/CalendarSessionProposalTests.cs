using Bunit;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6667 — the student's «Запропонувати заняття» entry from the calendar day-panel: the gate on the row
// (FlowCalendar) and the step itself (CalendarSessionProposal).
public sealed class CalendarSessionProposalTests : FlowOSTestContext
{
    // 12:00Z is 15:00 on the studio clock in September (Kyiv +3): 15 Sep is "today", 18:00 is still ahead.
    private static readonly DateTimeOffset Now = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 9, 15);

    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly PlatformActorId _practitioner = PlatformActorId.New();
    private readonly ISessionInterestClient _interest = Substitute.For<ISessionInterestClient>();
    private readonly IFollowedPractitionersClient _followed = Substitute.For<IFollowedPractitionersClient>();

    public CalendarSessionProposalTests()
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        Services.AddSingleton(new StudioTime(new ConfigurationBuilder().Build(), new FixedClock(Now)));
        Services.AddScoped(_ => _interest);
        Services.AddScoped(_ => _followed);
        _followed.GetAsync(_student, Arg.Any<CancellationToken>())
            .Returns([new FollowedPractitionerRow(_practitioner, "Марія")]);
    }

    // ── The row: FlowCalendar's gate ────────────────────────────────────────────

    [Fact]
    public async Task StudentDayPanel_OffersProposeRow_NextToFind()
    {
        var cut = await OpenDayAsync(CalendarRole.Consumer, withStep: true, Today);

        Assert.Equal(2, cut.FindAll(".fcal-panel .asr").Count);
    }

    [Fact]
    public async Task StudentDayPanel_WithoutTheStep_OffersOnlyFind()
    {
        var cut = await OpenDayAsync(CalendarRole.Consumer, withStep: false, Today);

        Assert.Single(cut.FindAll(".fcal-panel .asr"));
    }

    [Fact]
    public async Task CreatorDayPanel_NeverOffersProposeRow()
    {
        var cut = await OpenDayAsync(CalendarRole.Creator, withStep: true, Today);

        Assert.Single(cut.FindAll(".fcal-panel .asr"));
        Assert.Empty(cut.FindAll(".stub-step"));
    }

    [Fact]
    public async Task StudentOnAPastDay_IsNotOfferedTheProposeRow()
    {
        var cut = await OpenDayAsync(CalendarRole.Consumer, withStep: true, new DateOnly(2026, 9, 10));

        Assert.Single(cut.FindAll(".fcal-panel .asr"));
    }

    [Fact]
    public async Task PressingProposeRow_OpensTheStepForTheSelectedDay()
    {
        var day = new DateOnly(2026, 9, 20);
        var cut = await OpenDayAsync(CalendarRole.Consumer, withStep: true, day);

        await cut.FindAll(".fcal-panel .asr")[1].ClickAsync(new());

        Assert.Equal("2026-09-20", cut.Find(".stub-step").TextContent);
        Assert.Single(cut.FindAll(".fcal-panel .asr"));
    }

    [Fact]
    public async Task SendingFromTheStep_ClosesIt_AndShowsTheConfirmation()
    {
        var cut = await OpenDayAsync(CalendarRole.Consumer, withStep: true, Today);
        await cut.FindAll(".fcal-panel .asr")[1].ClickAsync(new());

        await cut.Find(".stub-sent").ClickAsync(new());

        Assert.Empty(cut.FindAll(".stub-step"));
        Assert.Equal(2, cut.FindAll(".fcal-panel .asr").Count);
        Assert.Single(cut.FindAll(".fcal-panel [role=status]"));
    }

    [Fact]
    public async Task ChoosingAnotherDay_DropsTheOpenStep()
    {
        var cut = await OpenDayAsync(CalendarRole.Consumer, withStep: true, Today);
        await cut.FindAll(".fcal-panel .asr")[1].ClickAsync(new());

        await cut.Find("[aria-label='20 September']").ClickAsync(new());

        Assert.Empty(cut.FindAll(".stub-step"));
        Assert.Equal(2, cut.FindAll(".fcal-panel .asr").Count);
    }

    // ── The step ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Step_SendsTheSelectedDayAtTheChosenTime_ToTheFollowedPractitioner()
    {
        var cut = await RenderStepAsync(new DateOnly(2026, 9, 20));

        await cut.Find("[name=propose-time-h]").ChangeAsync(new() { Value = "09" });
        await cut.Find("[name=propose-time-m]").ChangeAsync(new() { Value = "30" });
        await cut.Find("[name=propose-note]").ChangeAsync(new() { Value = "після роботи" });
        await cut.Find(".csp-actions .flow-btn-publish").ClickAsync(new());

        // 09:30 on the studio clock in September is 06:30Z (Kyiv +3).
        await _interest.Received(1).RequestAsync(
            _student, _practitioner, new DateTimeOffset(2026, 9, 20, 6, 30, 0, TimeSpan.Zero), SessionInterestRequest.DefaultFormat,
            "після роботи", null, Arg.Any<CancellationToken>());
    }

    // #6768 — the student chooses the format; the request carries what was chosen, not the preselected default.
    [Fact]
    public async Task Step_SendsTheFormatTheStudentChose()
    {
        var cut = await RenderStepAsync(Today);
        var formats = cut.FindAll(".opt-seg .opt-chip");
        Assert.Equal(2, formats.Count);
        Assert.Equal("true", formats[0].GetAttribute("aria-checked"));

        await formats[1].ClickAsync(new());
        await cut.Find(".csp-actions .flow-btn-publish").ClickAsync(new());

        await _interest.Received(1).RequestAsync(
            _student, _practitioner, Arg.Any<DateTimeOffset>(), SessionFormat.Group,
            Arg.Any<string?>(), null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Step_OnSuccess_ReportsSent()
    {
        bool? sent = null;
        var cut = await RenderStepAsync(Today, done: s => sent = s);

        await cut.Find(".csp-actions .flow-btn-publish").ClickAsync(new());

        Assert.True(sent);
    }

    [Fact]
    public async Task Step_Cancel_ReportsNotSent_AndSendsNothing()
    {
        bool? sent = null;
        var cut = await RenderStepAsync(Today, done: s => sent = s);

        await cut.Find(".csp-actions .flow-btn-link").ClickAsync(new());

        Assert.False(sent);
        await _interest.DidNotReceiveWithAnyArgs().RequestAsync(default, default, default, default, default, default, default);
    }

    [Fact]
    public async Task Step_ATimeAlreadyPastToday_DisablesSend()
    {
        var cut = await RenderStepAsync(Today);
        Assert.False(cut.Find(".csp-actions .flow-btn-publish").HasAttribute("disabled"));

        await cut.Find("[name=propose-time-h]").ChangeAsync(new() { Value = "09" });

        Assert.True(cut.Find(".csp-actions .flow-btn-publish").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData(DomainErrorCodes.Relationships.DuplicateInterestRequest)]
    [InlineData(DomainErrorCodes.Relationships.TooManyOpenRequests)]
    [InlineData(DomainErrorCodes.Relationships.WindowAlreadyPast)]
    [InlineData(DomainErrorCodes.Relationships.SelfRequestForbidden)]
    [InlineData(DomainErrorCodes.Relationships.InterestRequestUnavailable)]
    public async Task Step_EveryRefusal_RendersALocalizedMessage_AndKeepsTheStepOpen(string code)
    {
        _interest.RequestAsync(default, default, default, default, default, default, default)
            .ReturnsForAnyArgs<Task<SessionInterestRequestId>>(_ => throw new InvalidOperationException(code));
        bool? sent = null;
        var cut = await RenderStepAsync(Today, done: s => sent = s);

        await cut.Find(".csp-actions .flow-btn-publish").ClickAsync(new());

        var message = Assert.Single(cut.FindAll(".flow-inline-message-error")).TextContent;
        Assert.False(string.IsNullOrWhiteSpace(message));
        Assert.DoesNotContain("relationships.", message);
        Assert.Null(sent);
        Assert.False(cut.Find(".csp-actions .flow-btn-publish").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Step_WithNoFollowedPractitioner_OffersDiscoverInsteadOfSend()
    {
        _followed.GetAsync(_student, Arg.Any<CancellationToken>()).Returns([]);

        var cut = await RenderStepAsync(Today);

        Assert.Empty(cut.FindAll(".csp-actions"));
        Assert.Equal("/discover", cut.Find("a.flow-btn-link").GetAttribute("href"));
    }

    [Fact]
    public async Task Step_WhenTheFollowedListFailsToLoad_ShowsTheError_NotTheNoFollowedNote()
    {
        _followed.GetAsync(_student, Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<FollowedPractitionerRow>>(_ => throw new InvalidOperationException("boom"));

        var cut = await RenderStepAsync(Today);

        Assert.Single(cut.FindAll(".flow-inline-message-error"));
        Assert.Empty(cut.FindAll(".csp-note"));
        Assert.Empty(cut.FindAll(".csp-actions"));
    }

    // ── Helpers ─────────────────────────────────────────────────────────────────

    private async Task<IRenderedComponent<CalendarSessionProposal>> RenderStepAsync(DateOnly day, Action<bool>? done = null)
    {
        var cut = Render<CalendarSessionProposal>(p => p
            .Add(c => c.Day, day)
            .Add(c => c.Actor, _student)
            .Add(c => c.OnDone, EventCallback.Factory.Create<bool>(this, s => done?.Invoke(s))));
        await cut.WaitForStateAsync(() => !cut.Markup.Contains("Loading"));
        return cut;
    }

    // Opens the day-panel on `day` (the grid always shows the studio's current month, so the days used here
    // are all in September 2026). A stub fragment stands in for the step so the gate is tested alone.
    private async Task<IRenderedComponent<FlowCalendar<IEventFeedItem>>> OpenDayAsync(CalendarRole role, bool withStep, DateOnly day)
    {
        RenderFragment<(DateOnly Day, EventCallback<bool> Done)>? step = withStep
            ? arg => b =>
            {
                b.OpenElement(0, "span");
                b.AddAttribute(1, "class", "stub-step");
                b.AddContent(2, arg.Day.ToString("yyyy-MM-dd"));
                b.CloseElement();
                b.OpenElement(3, "button");
                b.AddAttribute(4, "class", "stub-sent");
                b.AddAttribute(5, "onclick", EventCallback.Factory.Create(this, () => arg.Done.InvokeAsync(true)));
                b.CloseElement();
            }
        : null;

        var cut = Render<FlowCalendar<IEventFeedItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.Role, role)
            .Add(c => c.ProposeStep, step)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        await cut.Find($"[aria-label='{day.Day} {MonthName(day)}']").ClickAsync(new());
        return cut;
    }

    private static string MonthName(DateOnly d) => d.ToString("d MMMM").Split(' ')[1];
}
