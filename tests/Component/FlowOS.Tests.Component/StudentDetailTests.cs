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

    [Fact]
    public void NotWelcomed_DockOffersGreet_AsAPrimaryKey()
    {
        // IconName ("check"/"back-arrow") is asserted rather than Label — the label text is localized
        // (resolves per-culture; "Привітати" only holds under uk-UA), the icon name is not.
        Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, false));

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.NotNull(dock.Current);
        var keys = dock.Current!.Keys!;
        Assert.Contains(keys, k => k.IconName == "check" && k.Kind == DockKeyKind.Primary);
        Assert.Contains(keys, k => k.IconName == "back-arrow");
    }

    [Fact]
    public void AlreadyWelcomed_DockIsCloseOnly()
    {
        Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        var keys = dock.Current!.Keys!;
        Assert.DoesNotContain(keys, k => k.IconName == "check");
        Assert.Contains(keys, k => k.IconName == "back-arrow");
    }

    [Fact]
    public async Task GreetKey_InvokesOnGreet_ThenOnClose()
    {
        var greeted = false;
        var closed = false;
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, false)
            .Add(c => c.OnGreet, () => greeted = true)
            .Add(c => c.OnClose, () => closed = true));

        var dock = Services.GetRequiredService<ShellDockState>();
        var greetKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(greetKey.OnClick.InvokeAsync);

        Assert.True(greeted);
        Assert.True(closed);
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

    // #4953 — «Прибрати» never shares "check"/"back-arrow" with the keys beside it (component-canon
    // §6b's destructive-key law); it is offered in BOTH welcome states, unlike Greet.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sever_IsAlwaysOffered_AsADangerKey(bool isWelcomed)
    {
        Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, isWelcomed));

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "remove" && k.Kind == DockKeyKind.Danger);
    }

    [Fact]
    public async Task SeverKey_CallsClient_ThenInvokesOnSever_ThenOnClose()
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

        var dock = Services.GetRequiredService<ShellDockState>();
        var severKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "remove");
        await cut.InvokeAsync(() => severKey.OnClick.InvokeAsync());

        Assert.Equal(teacherId, calledTeacher);
        Assert.Equal(student.StudentId, calledStudent!.Value.Value);
        Assert.True(severed);
        Assert.True(closed);
    }

    [Fact]
    public async Task SeverKey_OnFailure_ShowsNotice_AndDoesNotCloseOrInvokeOnSever()
    {
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient(
            severThrows: true));

        var severed = false;
        var closed = false;
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.OnSever, () => severed = true)
            .Add(c => c.OnClose, () => closed = true));

        var dock = Services.GetRequiredService<ShellDockState>();
        var severKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "remove");
        await cut.InvokeAsync(() => severKey.OnClick.InvokeAsync());

        Assert.False(severed);
        Assert.False(closed);
        Assert.Contains("sd-notice", cut.Markup);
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

        var keys = Services.GetRequiredService<ShellDockState>().Current!.Keys!;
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
        Assert.Contains(Services.GetRequiredService<ShellDockState>().Current!.Keys!,
            k => k.Kind == DockKeyKind.Primary && k is { IconName: "check", Enabled: false });

        cut.FindAll(".sd-plan")[0].Click();

        Assert.Contains(Services.GetRequiredService<ShellDockState>().Current!.Keys!,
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
        var back = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "back-arrow");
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
        var enrol = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "content");
        await cut.InvokeAsync(() => enrol.OnClick.InvokeAsync());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".sd-step")));
    }

    private async Task ConfirmEnrol(IRenderedComponent<StudentDetail> cut)
    {
        var confirm = Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k is { IconName: "check", Enabled: true });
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

        public Task<IReadOnlyList<TeacherChannelRowDto>> GetOpenChannelTeachersAsync(PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<TeacherChannelRowDto>>([]);

        public Task RevokeChannelAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<bool> HasOpenChannelAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }
}
