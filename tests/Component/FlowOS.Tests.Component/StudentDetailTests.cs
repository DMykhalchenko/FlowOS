using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #2417 — StudentDetail replaces the fd-ns-* card's inline «Привітати» button: the action lives on
// the contextual nav-dock (ShellDockState), mirroring EventDetail's Dock.Enter/Exit pattern.
public sealed class StudentDetailTests : FlowOSTestContext
{
    [Fact]
    public void RendersName_AndDiscipline()
    {
        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent(discipline: "Yoga")));

        Assert.Equal("Марія К.", cut.Find(".sd-hero-title").TextContent.Trim());
        Assert.Equal("Yoga", cut.Find(".sd-hero-ctx").TextContent.Trim());
    }

    // #8251 (board StudentCard) — the dock is «Назад · Записати» and nothing behind «Ще»; «Привітати» and «Прибрати» are rows of the card.
    [Fact]
    public void NotWelcomed_OffersGreetAsARow_AndTheDockHoldsNoGreetKey()
    {
        // IconName is asserted rather than Label — the label text is localized, the icon name is not.
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, false));

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.NotNull(dock.Current);
        var keys = dock.AllKeys();
        Assert.DoesNotContain(keys, k => k.IconName == "check");
        Assert.Contains(keys, k => k.IconName == "back-arrow");
        Assert.True(keys.Count <= 2, "the board's dock is «Назад · Записати»");
        Assert.Single(cut.FindAll(".sd-act:not(.sd-act--danger)"));
    }

    [Fact]
    public void AlreadyWelcomed_HasNoGreetRow_AndTheDockIsBackOnlyOnARevokedChannel()
    {
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, true));

        Assert.Empty(cut.FindAll(".sd-act:not(.sd-act--danger)"));
        // Control: the row list is there — it is the greet row that is absent, not the whole block.
        Assert.Single(cut.FindAll(".sd-act--danger"));
        Assert.Contains(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.IconName == "back-arrow");
    }

    [Fact]
    public async Task GreetRow_InvokesOnGreet_ThenOnClose()
    {
        var greeted = false;
        var closed = false;
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, false)
            .Add(c => c.OnGreet, () => greeted = true)
            .Add(c => c.OnClose, () => closed = true));

        await cut.InvokeAsync(() => cut.Find(".sd-act:not(.sd-act--danger)").Click());

        cut.WaitForAssertion(() =>
        {
            Assert.True(greeted);
            Assert.True(closed);
        });
    }

    [Fact]
    public void Dispose_ExitsTheDock()
    {
        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.True(dock.ContextActive);

        cut.Instance.Dispose();

        Assert.False(dock.ContextActive);
    }

    // ── D41-F6a / D41-F6b (#7748) — removing a student is a STEP of this sheet, not a key that runs on the first press ──
    // #4953 — «Прибрати» never shares "check"/"back-arrow" with the keys beside it; it is offered in BOTH welcome
    // states, unlike Greet. It is an ordinary key now (it only OPENS the step); the destructive key lives in the step.
    private ShellNotices Notices => Services.GetRequiredService<ShellNotices>();

    private IReadOnlyList<DockKey> Keys => Services.GetRequiredService<ShellDockState>().AllKeys();

    private async Task OpenTheSeverStepAsync(IRenderedComponent<StudentDetail> cut)
    {
        await cut.InvokeAsync(() => cut.WaitForElement(".sd-act--danger").Click());
        cut.WaitForAssertion(() => Assert.Contains(Keys, k => k.Role == DockRoles.Confirm));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sever_IsAlwaysOffered_AsTheLastRow_NeverAsAKey(bool isWelcomed)
    {
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, isWelcomed));

        var rows = cut.FindAll(".sd-acts > .sd-act");
        Assert.Contains("sd-act--danger", rows[^1].ClassList);
        Assert.DoesNotContain(Keys, k => k.Role == DockRoles.ConfirmOpener || k.Kind == DockKeyKind.Danger || k.IconName == "remove");
    }

    [Fact]
    public async Task SeverRow_OnlyOpensTheStep_AndCallsNothing()
    {
        var calls = 0;
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient(onSever: (_, _) => calls++));
        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()));

        await OpenTheSeverStepAsync(cut);

        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task TheStep_ReplacesTheBody_KeepsTheHero_AndTheDockIsBackAndTheDestructiveKey_WithNoReasonAsked()
    {
        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()));

        await OpenTheSeverStepAsync(cut);

        Assert.Contains("Remove this student?", cut.Markup);
        Assert.NotEmpty(cut.FindAll(".sd-hero"));
        Assert.Empty(cut.FindAll(".sd-rows"));
        Assert.Empty(cut.FindAll(".sd-history"));
        Assert.Equal([DockRoles.Back, DockRoles.Confirm], Keys.Select(k => k.Role));
        Assert.Equal("Remove the student", Keys[1].Label);
        Assert.Equal(DockKeyKind.Danger, Keys[1].Kind);
        Assert.True(Keys[1].Enabled);
        Assert.Empty(cut.FindAll("[data-confirm-required]"));
    }

    [Fact]
    public async Task TheStep_SaysWhatTheSeverDoes_AndThatTheStudentIsNotNotified()
    {
        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()));

        await OpenTheSeverStepAsync(cut);

        var text = cut.Find(".fcs-consequences").TextContent;
        Assert.Contains("deleted", text);
        Assert.Contains("not notified", text);
        Assert.Contains("bookings", text);
    }

    [Fact]
    public async Task Confirming_CallsClient_ThenInvokesOnSever_ThenOnClose_AndAnnouncesIt()
    {
        var teacherId = new PlatformActorId(Guid.NewGuid());
        var student = MakeStudent();
        PlatformActorId? calledTeacher = null;
        PlatformActorId? calledStudent = null;
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient(
            onSever: (t, s) => { calledTeacher = t; calledStudent = s; }));

        var severed = false;
        var closed = false;
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, student)
            .Add(c => c.TeacherId, teacherId)
            .Add(c => c.OnSever, () => severed = true)
            .Add(c => c.OnClose, () => closed = true));
        await OpenTheSeverStepAsync(cut);

        await cut.InvokeAsync(Keys.Single(k => k.Role == DockRoles.Confirm).OnClick.InvokeAsync);

        Assert.Equal(teacherId, calledTeacher);
        Assert.Equal(student.StudentId, calledStudent!.Value.Value);
        Assert.True(severed);
        Assert.True(closed);
        Assert.Equal("Student removed", Notices.Announcement);
    }

    [Fact]
    public async Task Back_ReturnsTheBody_AndTheSheetsOwnDock_WithoutSevering()
    {
        var calls = 0;
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient(onSever: (_, _) => calls++));
        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()));
        await OpenTheSeverStepAsync(cut);

        await cut.InvokeAsync(Keys.Single(k => k.Role == DockRoles.Back).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sd-rows")));
        Assert.NotEmpty(cut.FindAll(".sd-act--danger"));
        Assert.DoesNotContain(Keys, k => k.Role == DockRoles.Confirm);
        Assert.Equal(0, calls);
        Assert.Null(Notices.Announcement);
    }

    [Fact]
    public async Task AFailure_StaysOnTheStep_SaysSoOnce_KeepsTheKeyEnabled_AndAnnouncesNothing()
    {
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient(
            severThrows: true));

        var severed = false;
        var closed = false;
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.OnSever, () => severed = true)
            .Add(c => c.OnClose, () => closed = true));
        await OpenTheSeverStepAsync(cut);

        await cut.InvokeAsync(Keys.Single(k => k.Role == DockRoles.Confirm).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.Equal("alert", cut.Find(".flow-inline-message").GetAttribute("role")));
        Assert.Contains("Remove this student?", cut.Markup);
        Assert.False(severed);
        Assert.False(closed);
        Assert.Null(Notices.Announcement);
        // The page's own notice must not be drawn a second time under the step; and the destructive key must not be
        // disabled while the action ran — a disabled button drops the focus to the document (#7752).
        Assert.DoesNotContain("sd-notice", cut.Markup);
        Assert.True(Keys.Single(k => k.Role == DockRoles.Confirm).Enabled);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RendersEdgeFactRows_InEveryGreetState(bool welcomed)
    {
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, welcomed));

        Assert.Equal(2, cut.FindAll(".sd-row").Count);
    }

    [Fact]
    public void ChannelRow_DiffersBetweenOpenAndRevoked()
    {
        var open = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent(channelOpen: true)));
        var openValue = open.FindAll(".sd-row-rt")[1].TextContent.Trim();

        var revoked = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent(channelOpen: false)));
        var revokedValue = revoked.FindAll(".sd-row-rt")[1].TextContent.Trim();

        Assert.NotEmpty(openValue);
        Assert.NotEmpty(revokedValue);
        Assert.NotEqual(openValue, revokedValue);
    }

    // #6547 — «Заняття разом» auto-loads with no dock key (component-canon §6b, #3111/#3298 shape).
    [Fact]
    public void NoSharedHistory_RendersHeadingAndEmptyHint_NotTheList()
    {
        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()));

        Assert.NotEmpty(cut.FindAll(".sd-history-heading"));
        Assert.NotEmpty(cut.FindAll(".sd-history-hint"));
        Assert.Empty(cut.FindAll(".sd-history-list"));
    }

    [Fact]
    public void SharedHistory_RendersCountLabel_AndOneNavigatingRowPerBooking()
    {
        var teacherId = new PlatformActorId(Guid.NewGuid());
        var student = MakeStudent();
        var slotId = Guid.NewGuid();
        Services.AddScoped<IStudentBookingClient>(_ => new FakeStudentBookingClient(
        [
            new EnrichedBookingDto(
                Guid.NewGuid(), Guid.NewGuid(), "Студія «Дихання»", slotId, "Hatha",
                DateTimeOffset.UtcNow.AddDays(-7), DateTimeOffset.UtcNow.AddDays(-7).AddHours(1),
                "Confirmed", DateTimeOffset.UtcNow.AddDays(-8), null, null,
                InstructorDisplayName: "Викладач", InstructorActorId: teacherId.Value)
        ]));

        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, student)
            .Add(c => c.TeacherId, teacherId));

        Assert.Contains("1", cut.Find(".sd-history-label").TextContent);
        var link = cut.Find($"a[href='/me/event/{slotId}']");
        Assert.Contains("Студія «Дихання»", link.TextContent);
    }

    // #6547 — a failed fetch degrades the region to a refused state rather than throwing through
    // OnParametersSetAsync, which would otherwise blank the whole feed page (one ErrorBoundary covers
    // the entire body — MainLayout.razor).
    [Fact]
    public void HistoryFetchFails_ShowsRefusedHint_NotAnException()
    {
        Services.AddScoped<IStudentBookingClient>(_ => new ThrowingStudentBookingClient());

        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()));

        Assert.NotEmpty(cut.FindAll(".sd-history-heading"));
        Assert.Contains(cut.FindAll(".sd-history-hint"), n => n.GetAttribute("role") == "alert");
        Assert.Empty(cut.FindAll(".sd-history-list"));
    }

    // #6592 — «Записати на план»: EnrolIntoTeacherPlanAsync's first caller. A key never offers what the
    // domain would refuse, so it is ABSENT (not disabled) once the student revoked the channel.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void EnrolKey_IsOffered_OnlyWhileTheChannelIsOpen(bool channelOpen, bool offered)
    {
        Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent(channelOpen: channelOpen)));

        var keys = Services.GetRequiredService<ShellDockState>().AllKeys();
        Assert.Equal(offered, keys.Any(k => k.IconName == "content"));
    }

    [Fact]
    public async Task EnrolStep_ListsThePublishedPlans_AndConfirmStaysDisabledUntilOneIsChosen()
    {
        var teacherId = new PlatformActorId(Guid.NewGuid());
        var (_, plans) = RegisterEnrolClients([Plan("Осінній курс", 4), Plan("Дихання", 2)]);

        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()).Add(c => c.TeacherId, teacherId));
        await OpenEnrolStep(cut);

        await plans.Received(1).GetOwnedPathsAsync(
            PlanOwner.Practitioner(teacherId), LearningPathStatus.Published, Arg.Any<PageRequest>(), Arg.Any<CancellationToken>());
        Assert.Equal(2, cut.FindAll(".sd-plan").Count);
        Assert.Contains(Services.GetRequiredService<ShellDockState>().AllKeys(),
            k => k.Kind == DockKeyKind.Primary && k is { IconName: "check", Enabled: false });

        cut.FindAll(".sd-plan")[0].Click();

        Assert.Contains(Services.GetRequiredService<ShellDockState>().AllKeys(),
            k => k.Kind == DockKeyKind.Primary && k is { IconName: "check", Enabled: true });
        Assert.Equal("true", cut.FindAll(".sd-plan")[0].GetAttribute("aria-checked"));
    }

    [Fact]
    public async Task EnrolStep_WithNoPublishedPlans_ShowsTheHint_AndNoPlanRows()
    {
        RegisterEnrolClients([]);

        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()));
        await OpenEnrolStep(cut);

        Assert.Empty(cut.FindAll(".sd-plan"));
        Assert.NotEmpty(cut.FindAll(".sd-step .sd-history-hint"));
    }

    [Fact]
    public async Task EnrolStep_Confirm_EnrolsTheStudentIntoTheChosenPlan_ThenReturnsToTheBaseView()
    {
        var teacherId = new PlatformActorId(Guid.NewGuid());
        var student = MakeStudent();
        var plan = Plan("Осінній курс", 4);
        var (enrollments, _) = RegisterEnrolClients([plan]);

        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, student).Add(c => c.TeacherId, teacherId));
        await OpenEnrolStep(cut);
        cut.Find(".sd-plan").Click();
        await ConfirmEnrol(cut);

        await enrollments.Received(1).EnrolIntoTeacherPlanAsync(
            teacherId, plan.Id, new PlatformActorId(student.StudentId), Arg.Any<CancellationToken>());
        Assert.Empty(cut.FindAll(".sd-step"));
        Assert.Contains("Осінній курс", cut.Find(".sd-notice").TextContent);
    }

    [Fact]
    public async Task EnrolStep_DomainRefusal_StaysOnTheStep_WithAnInlineNotice()
    {
        var (enrollments, _) = RegisterEnrolClients([Plan("Осінній курс", 4)]);
        enrollments.EnrolIntoTeacherPlanAsync(default, default, default, default)
            .ReturnsForAnyArgs<Task<StudentEnrollmentView>>(_ => throw new InvalidOperationException(DomainErrorCodes.Enrollment.AlreadyEnrolled));

        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()));
        await OpenEnrolStep(cut);
        cut.Find(".sd-plan").Click();
        await ConfirmEnrol(cut);

        Assert.NotEmpty(cut.FindAll(".sd-step"));
        Assert.NotEmpty(cut.FindAll(".sd-notice"));
    }

    [Fact]
    public async Task EnrolStep_Back_ReturnsToTheBaseView_WithoutClosingTheSheet()
    {
        RegisterEnrolClients([Plan("Осінній курс", 4)]);
        var closed = false;

        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()).Add(c => c.OnClose, () => closed = true));
        await OpenEnrolStep(cut);
        var back = Assert.Single(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.IconName == "back-arrow");
        await cut.InvokeAsync(() => back.OnClick.InvokeAsync());

        Assert.Empty(cut.FindAll(".sd-step"));
        Assert.Equal(2, cut.FindAll(".sd-row").Count);
        Assert.False(closed);
    }

    private (IEnrollmentClient Enrollments, ILearningPathClient Plans) RegisterEnrolClients(IReadOnlyList<LearningPathListItemDto> published)
    {
        var plans = Substitute.For<ILearningPathClient>();
        plans.GetOwnedPathsAsync(default!, default, default!, default)
            .ReturnsForAnyArgs(_ => Task.FromResult(PagedResult<LearningPathListItemDto>.From(published, published.Count, PageRequest.Of(1, 50))));
        var enrollments = Substitute.For<IEnrollmentClient>();
        Services.AddSingleton(plans);
        Services.AddSingleton(enrollments);
        return (enrollments, plans);
    }

    private async Task OpenEnrolStep(IRenderedComponent<StudentDetail> cut)
    {
        var enrol = Assert.Single(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.IconName == "content");
        await cut.InvokeAsync(() => enrol.OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sd-step")));
    }

    private async Task ConfirmEnrol(IRenderedComponent<StudentDetail> cut)
    {
        var confirm = Assert.Single(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k is { IconName: "check", Enabled: true });
        await cut.InvokeAsync(() => confirm.OnClick.InvokeAsync());
    }

    private static LearningPathListItemDto Plan(string title, int steps) =>
        new(Guid.NewGuid(), title.ToLowerInvariant().Replace(' ', '-'), title, "Published", steps, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

    private sealed class ThrowingStudentBookingClient : IStudentBookingClient
    {
        public Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(
            PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<EnrichedBookingDto>>([]);

        public Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(
            PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<EnrichedBookingDto>>([]);

        public Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryWithTeacherAsync(
            PlatformActorId studentActorId, PlatformActorId teacherActorId, CancellationToken cancellationToken)
            => throw new InvalidOperationException("boom");
    }

    private sealed class FakeStudentBookingClient(IReadOnlyList<EnrichedBookingDto> history) : IStudentBookingClient
    {
        public Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(
            PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<EnrichedBookingDto>>([]);

        public Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(
            PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<EnrichedBookingDto>>([]);

        public Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryWithTeacherAsync(
            PlatformActorId studentActorId, PlatformActorId teacherActorId, CancellationToken cancellationToken)
            => Task.FromResult(history);
    }

    // #6726 — «Привітано» is the sheet's one badge, drawn only once greeted; the hero's sub-line keeps saying when they
    // arrived either way.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void GreetedState_IsABadge_NotTheHeroSubLine(bool welcomed, int badges)
    {
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, welcomed));

        Assert.Equal(badges, cut.FindAll(".sd-badge").Count);
        Assert.DoesNotContain("sd-badge--wait", cut.Markup);
        Assert.Equal(
            Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()).Add(c => c.IsWelcomed, false)).Find(".sd-hero-sub").TextContent.Trim(),
            cut.Find(".sd-hero-sub").TextContent.Trim());
    }

    private static NewStudentFeedItem MakeStudent(string? discipline = null, bool channelOpen = true) =>
        new(Guid.NewGuid(), "Марія К.", discipline, "wood", null, DateTimeOffset.UtcNow, channelOpen);

    private sealed class FakeTeacherStudentEdgeClient(
        Action<PlatformActorId, PlatformActorId>? onSever = null, bool severThrows = false)
        : ITeacherStudentEdgeClient
    {
        public Task EstablishAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SeverAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
        {
            if (severThrows)
                throw new InvalidOperationException("relationships.edge_not_found");

            onSever?.Invoke(teacherId, studentId);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<PlatformActorId>> GetStudentsAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PlatformActorId>>([]);



        public Task<bool> HasOpenChannelAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }
}
