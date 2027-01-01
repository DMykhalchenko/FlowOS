using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.LearningPaths;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #5246 — the student's own drill-in of one enrollment. What must hold: a pending step is a per-row
// INPUT that calls MarkStepComplete immediately (component-canon §6b — "a body may own an input, never
// a trigger"), a completed step's checkbox is DISABLED (StepProgress.Complete() has no inverse), and a
// refused tap renders its error under that ROW, never the whole sheet.
public sealed class EnrollmentDetailTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset s_enrolledAt = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid EnrollmentId = Guid.NewGuid();
    private static readonly Guid LearningPathId = Guid.NewGuid();
    private static readonly Guid RequiredStepId = Guid.NewGuid();
    private static readonly Guid OptionalStepId = Guid.NewGuid();

    private static EnrollmentFeedItem Item(string status = "Active") => new(new StudentEnrollmentSummary(
        Tenant.Value, "Flow Studio", FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner.Studio(Tenant),
        EnrollmentId, LearningPathId, "Yoga for beginners", status,
        DateTimeOffset.UtcNow.AddDays(-3), status == "Completed" ? DateTimeOffset.UtcNow.AddDays(-1) : null,
        RequiredTotal: 1, RequiredComplete: 0));

    private static IReadOnlyList<PublishedStepDto> Steps() =>
    [
        new(RequiredStepId, 1, "Intro class", IsRequired: true),
        new(OptionalStepId, 2, "Homework", IsRequired: false),
    ];

    // #6726 — the status pill left the hero's eyebrow; it is the sheet's one badge, at the grammar's metrics.
    [Theory]
    [InlineData("Active", "ok")]
    [InlineData("Completed", "ok")]
    [InlineData("Withdrawn", "term")]
    public void Status_IsTheOneBadge_ToneFollowingTheState(string status, string tone)
    {
        var progress = new EnrollmentProgressView(EnrollmentId, LearningPathId, Guid.NewGuid(), status,
            DateTimeOffset.UtcNow, null, []);
        RegisterClients(new FakeLearningPathClient([]), new FakeEnrollmentClient(progress));

        var cut = Render<EnrollmentDetail>(p => p.Add(c => c.Enrollment, Item(status)));

        var badge = Assert.Single(cut.FindAll(".end-badge"));
        Assert.Contains($"end-badge--{tone}", badge.ClassList);
        Assert.Empty(cut.FindAll(".end-pill"));
        Assert.DoesNotContain(badge.TextContent.Trim(), cut.Find(".end-hero-ctx").TextContent);
    }

    [Fact]
    public void PendingStep_RendersAnEnabledCheckbox_CompletedStep_RendersADisabledOne()
    {
        var progress = new EnrollmentProgressView(EnrollmentId, LearningPathId, Guid.NewGuid(), "Active",
            DateTimeOffset.UtcNow, null,
            [new StepProgressDto(RequiredStepId, true, false, null), new StepProgressDto(OptionalStepId, false, true, DateTimeOffset.UtcNow)]);
        RegisterClients(new FakeLearningPathClient(Steps()), new FakeEnrollmentClient(progress));

        var cut = Render<EnrollmentDetail>(p => p
            .Add(c => c.Enrollment, Item()));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".end-row").Count));
        Assert.Single(cut.FindAll("button.end-box--pending:not(:disabled)"));
        Assert.Single(cut.FindAll("span.end-box--done"));
        // The optional step's marker renders; the required one's does not.
        Assert.Single(cut.FindAll(".end-row-opt"));
    }

    [Fact]
    public async Task TappingAPendingStep_CallsMarkStepComplete_AndFlipsToDone()
    {
        var progress = new EnrollmentProgressView(EnrollmentId, LearningPathId, Guid.NewGuid(), "Active",
            DateTimeOffset.UtcNow, null, [new StepProgressDto(RequiredStepId, true, false, null)]);
        var enrollmentClient = new FakeEnrollmentClient(progress);
        RegisterClients(new FakeLearningPathClient([Steps()[0]]), enrollmentClient);

        var cut = Render<EnrollmentDetail>(p => p
            .Add(c => c.Enrollment, Item()));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.end-box--pending")));

        // The handler's NEXT read (after the tap) reports the step complete — MarkStepComplete's own
        // read-back, never inferred client-side (spec's own reasoning).
        enrollmentClient.NextMarkResult = new EnrollmentProgressView(EnrollmentId, LearningPathId, Guid.NewGuid(), "Active",
            DateTimeOffset.UtcNow, null, [new StepProgressDto(RequiredStepId, true, true, DateTimeOffset.UtcNow)]);

        await cut.InvokeAsync(() => cut.Find("button.end-box--pending").Click());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("button.end-box--pending")));
        Assert.Single(cut.FindAll("span.end-box--done"));
        Assert.Equal(1, enrollmentClient.MarkCallCount);
        Assert.Equal(RequiredStepId, enrollmentClient.LastMarkedStepId);
    }

    [Fact]
    public async Task RefusedTap_RendersTheRowsOwnError_AndLeavesTheCheckboxPending()
    {
        var progress = new EnrollmentProgressView(EnrollmentId, LearningPathId, Guid.NewGuid(), "Active",
            DateTimeOffset.UtcNow, null, [new StepProgressDto(RequiredStepId, true, false, null)]);
        var enrollmentClient = new FakeEnrollmentClient(progress) { NextMarkThrows = "enrollment.not_active" };
        RegisterClients(new FakeLearningPathClient([Steps()[0]]), enrollmentClient);

        var cut = Render<EnrollmentDetail>(p => p
            .Add(c => c.Enrollment, Item()));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button.end-box--pending")));

        await cut.InvokeAsync(() => cut.Find("button.end-box--pending").Click());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".end-row-err")));
        Assert.Single(cut.FindAll("button.end-box--pending")); // still pending, not flipped to done
    }

    [Fact]
    public void TerminalEnrollment_ShowsNoInteractiveSteps()
    {
        var progress = new EnrollmentProgressView(EnrollmentId, LearningPathId, Guid.NewGuid(), "Completed",
            DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(-1),
            [new StepProgressDto(RequiredStepId, true, true, DateTimeOffset.UtcNow.AddDays(-1))]);
        RegisterClients(new FakeLearningPathClient([Steps()[0]]), new FakeEnrollmentClient(progress));

        var cut = Render<EnrollmentDetail>(p => p
            .Add(c => c.Enrollment, Item("Completed")));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".end-outcome")));
        Assert.Empty(cut.FindAll("button.end-box--pending"));
    }

    // ── D41-F6a / D41-F6b (#7749) — the withdraw is terminal, so it is a STEP of this sheet, not a key that runs on the first press ──
    private ShellNotices Notices => Services.GetRequiredService<ShellNotices>();

    private IReadOnlyList<DockKey> Keys => Services.GetRequiredService<ShellDockState>().Current!.Keys!;

    private static EnrollmentFeedItem FormItem(string form, string status = "Active") => new(Item(status).Summary with
    {
        OwnerName = "Марія Б.",
        Form = form,
        LevelName = form == "Levels" ? "Basic" : null,
        LevelIndex = form == "Levels" ? 1 : null,
        LevelCount = form == "Levels" ? 3 : 0,
        Levels = form == "Levels" ? ["Beginner", "Basic", "Middle"] : null,
        HoursMinutes = form == "Hours" ? 750 : 0,
        HoursGoalMinutes = form == "Hours" ? 2400 : null,
        RequiredTotal = 0,
    });

    private IRenderedComponent<EnrollmentDetail> RenderForm(EnrollmentFeedItem item)
    {
        // A plan with no steps is all on its row: a read would fail here.
        RegisterClients(new FakeLearningPathClient([]), new FakeEnrollmentClient(ActiveProgress()) { ReadFails = true });
        return Render<EnrollmentDetail>(p => p.Add(c => c.Enrollment, item));
    }

    // #13924, board MyPlanLevels — the levels by name, the ones behind passed, the current one the person's; no step count, no «Active» badge; «Withdraw» and «Done».
    [Fact]
    public void APlanByLevels_ShowsItsLevels_AndNoStepCount()
    {
        var cut = RenderForm(FormItem("Levels"));

        Assert.Equal(["1 · Beginner passed", "2 · Basic your level", "3 · Middle"],
            cut.FindAll(".end-level").Select(l => string.Join(' ', l.Children.Select(c => c.TextContent.Trim()))));
        Assert.Equal("Марія Б. · levels", cut.Find(".end-hero-sub").TextContent.Trim());
        Assert.Equal("Basic", cut.Find(".end-fact dd").TextContent.Trim());
        Assert.Equal("Марія Б marks your level.", cut.Find(".end-note").TextContent.Trim());
        Assert.Empty(cut.FindAll(".end-badge"));
        Assert.Empty(cut.FindAll(".end-failed"));
        Assert.Equal(["Withdraw", "Done"], Keys.Select(k => k.Label));
        Assert.Equal((DockKeyKind.Primary, DockRoles.Done), (Keys[1].Kind, Keys[1].Role));
    }

    // Board MyPlanHours — the hours of the goal in words and as a bar.
    [Fact]
    public void APlanByHours_ShowsItsHours_AsWordsAndABar()
    {
        var cut = RenderForm(FormItem("Hours"));

        Assert.Equal("12 of 40 h", cut.Find(".end-fact dd").TextContent.Trim());
        var bar = cut.Find("progress.end-bar");
        Assert.Equal(("750", "2400"), (bar.GetAttribute("value"), bar.GetAttribute("max")));
        Assert.Empty(cut.FindAll(".end-level"));
        Assert.Equal(["Withdraw", "Done"], Keys.Select(k => k.Label));
    }

    [Fact]
    public void AFinishedPlanByLevels_HasEveryLevelPassed_AndOnlyDone()
    {
        var cut = RenderForm(FormItem("Levels", "Completed"));

        Assert.All(cut.FindAll(".end-level"), l => Assert.Contains("end-level--done", l.ClassList));
        Assert.Single(cut.FindAll(".end-badge"));
        Assert.Equal(["Done"], Keys.Select(k => k.Label));
    }

    private static EnrollmentProgressView ActiveProgress() => new(EnrollmentId, LearningPathId, Guid.NewGuid(), "Active",
        DateTimeOffset.UtcNow, null, [new StepProgressDto(RequiredStepId, true, false, null)]);

    private async Task<(IRenderedComponent<EnrollmentDetail> Cut, FakeEnrollmentClient Client)> OpenTheStepAsync(
        Action<FakeEnrollmentClient>? configure = null, Action<ComponentParameterCollectionBuilder<EnrollmentDetail>>? parameters = null)
    {
        var client = new FakeEnrollmentClient(ActiveProgress());
        configure?.Invoke(client);
        RegisterClients(new FakeLearningPathClient(Steps()), client);
        var cut = Render<EnrollmentDetail>(p =>
        {
            p.Add(c => c.Enrollment, Item());
            parameters?.Invoke(p);
        });
        cut.WaitForAssertion(() => Assert.Contains(Keys, k => k.Role == DockRoles.ConfirmOpener));
        await cut.InvokeAsync(Keys.Single(k => k.Role == DockRoles.ConfirmOpener).OnClick.InvokeAsync);
        cut.WaitForAssertion(() => Assert.Contains(Keys, k => k.Role == DockRoles.Confirm));
        return (cut, client);
    }

    [Fact]
    public void ActiveEnrollment_OffersWithdrawAsAnOrdinaryOpenerKey_NeverAsDanger()
    {
        RegisterClients(new FakeLearningPathClient(Steps()), new FakeEnrollmentClient(ActiveProgress()));

        var cut = Render<EnrollmentDetail>(p => p.Add(c => c.Enrollment, Item()));

        cut.WaitForAssertion(() => Assert.Contains(Keys, k => k.Role == DockRoles.ConfirmOpener));
        var key = Assert.Single(Keys, k => k.Role == DockRoles.ConfirmOpener);
        Assert.Equal("Withdraw", key.Label);
        Assert.Equal(DockKeyKind.Default, key.Kind);
        Assert.True(key.Enabled);
        Assert.NotEqual("back-arrow", key.IconName); // never shares a glyph with the exit key beside it
        Assert.DoesNotContain(Keys, k => k.Kind == DockKeyKind.Danger);
    }

    [Fact]
    public void TerminalEnrollment_OffersNoWithdrawKey()
    {
        var progress = new EnrollmentProgressView(EnrollmentId, LearningPathId, Guid.NewGuid(), "Completed",
            DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(-1),
            [new StepProgressDto(RequiredStepId, true, true, DateTimeOffset.UtcNow.AddDays(-1))]);
        RegisterClients(new FakeLearningPathClient([Steps()[0]]), new FakeEnrollmentClient(progress));

        var cut = Render<EnrollmentDetail>(p => p
            .Add(c => c.Enrollment, Item("Completed")));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Danger);
    }

    [Fact]
    public async Task TheOpenerKey_OnlyOpensTheStep_AndWithdrawsNothing()
    {
        var (_, client) = await OpenTheStepAsync();

        Assert.False(client.WithdrawCalled);
    }

    [Fact]
    public async Task TheStep_ReplacesTheBody_KeepsTheHero_AndTheDockIsBackAndTheDestructiveKey_WithNoReasonAsked()
    {
        var (cut, _) = await OpenTheStepAsync();

        Assert.Contains("Withdraw from this plan?", cut.Markup);
        Assert.Contains("Yoga for beginners", cut.Find(".end-hero-title").TextContent);
        Assert.Empty(cut.FindAll(".end-rows"));
        Assert.Empty(cut.FindAll(".end-badge"));
        Assert.Equal([DockRoles.Back, DockRoles.Confirm], Keys.Select(k => k.Role));
        Assert.Equal("Withdraw", Keys[1].Label);
        Assert.Equal(DockKeyKind.Danger, Keys[1].Kind);
        Assert.True(Keys[1].Enabled);
        Assert.Empty(cut.FindAll("[data-confirm-required]"));
    }

    [Fact]
    public async Task TheStep_SaysWhatTheWithdrawDoes_AndThatNobodyIsNotified()
    {
        var (cut, _) = await OpenTheStepAsync();

        var text = cut.Find(".fcs-consequences").TextContent;
        Assert.Contains("cannot be reopened", text);
        Assert.Contains("new one", text);
        Assert.Contains("Nobody is notified", text);
    }

    [Fact]
    public async Task Confirming_CallsWithdraw_RaisesOnResolved_WithTheReadBackState_AndAnnouncesIt()
    {
        EnrollmentProgressView? resolved = null;
        var (cut, client) = await OpenTheStepAsync(
            c => c.NextWithdrawResult = ActiveProgress() with { Status = "Withdrawn" },
            p => p.Add(c => c.OnResolved, r => resolved = r));

        await cut.InvokeAsync(Keys.Single(k => k.Role == DockRoles.Confirm).OnClick.InvokeAsync);

        Assert.True(client.WithdrawCalled);
        Assert.Equal(EnrollmentId, client.LastWithdrawnEnrollmentId);
        // The state the store reports, never one the sheet inferred from "the call did not throw".
        Assert.Equal("Withdrawn", resolved?.Status);
        Assert.Equal("Enrolment withdrawn", Notices.Announcement);
    }

    [Fact]
    public async Task Back_ReturnsTheBody_AndTheSheetsOwnDock_WithoutWithdrawing()
    {
        var (cut, client) = await OpenTheStepAsync();

        await cut.InvokeAsync(Keys.Single(k => k.Role == DockRoles.Back).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".end-rows")));
        Assert.Contains(Keys, k => k.Role == DockRoles.ConfirmOpener);
        Assert.DoesNotContain(Keys, k => k.Role == DockRoles.Confirm);
        Assert.False(client.WithdrawCalled);
        Assert.Null(Notices.Announcement);
    }

    [Fact]
    public async Task ARefusal_StaysOnTheStep_SaysSoOnce_KeepsTheKeyEnabled_AndAnnouncesNothing()
    {
        var resolved = false;
        var (cut, _) = await OpenTheStepAsync(
            c => c.NextWithdrawThrows = "enrollment.not_active",
            p => p.Add(c => c.OnResolved, _ => resolved = true));

        await cut.InvokeAsync(Keys.Single(k => k.Role == DockRoles.Confirm).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.Equal("alert", cut.Find(".flow-inline-message").GetAttribute("role")));
        Assert.Contains("Withdraw from this plan?", cut.Markup);
        // The sheet's own error slot is not drawn a second time under the step.
        Assert.Single(cut.FindAll(".flow-inline-message-error"));
        Assert.False(resolved);
        Assert.Null(Notices.Announcement);
        // A disabled key drops the focus to the document while the action runs (#7752).
        Assert.True(Keys.Single(k => k.Role == DockRoles.Confirm).Enabled);
    }

    // #13924: the answer to «leave» may come after the sheet was given another plan (beside its list on a wide screen).
    [Fact]
    public async Task ARefusalThatComesAfterAnotherPlanWasOpened_IsNotSaidOnIt()
    {
        var answer = new TaskCompletionSource<EnrollmentProgressView>();
        var (cut, client) = await OpenTheStepAsync(c => c.Withdrawing = answer.Task);

        var confirm = cut.InvokeAsync(Keys.Single(k => k.Role == DockRoles.Confirm).OnClick.InvokeAsync);
        var other = Item().Summary with { EnrollmentId = Guid.NewGuid(), LearningPathTitle = "Ashtanga" };
        cut.Render(p => p.Add(c => c.Enrollment, new EnrollmentFeedItem(other)));
        answer.SetException(new InvalidOperationException("enrollment.not_active"));
        await confirm;

        Assert.True(client.WithdrawCalled);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[aria-busy='true']")));
        Assert.Empty(cut.FindAll("[role='alert']"));
    }

    // #13921 — a sheet that could not be read said nothing: it stood with no steps, as a plan that has none.
    [Fact]
    public async Task AFailedRead_SaysSo_AndIsAskedForAgain()
    {
        var progress = new EnrollmentProgressView(EnrollmentId, LearningPathId, Guid.NewGuid(), "Active", s_enrolledAt, null, [new StepProgressDto(RequiredStepId, true, false, null)]);
        var enrollments = new FakeEnrollmentClient(progress) { ReadFails = true };
        RegisterClients(new FakeLearningPathClient(Steps()), enrollments);

        var cut = Render<EnrollmentDetail>(p => p.Add(c => c.Enrollment, Item()));

        cut.WaitForAssertion(() => Assert.Contains("The plan could not be loaded.", cut.Find("[role='alert']").TextContent));
        Assert.Empty(cut.FindAll(".end-row"));

        enrollments.ReadFails = false;
        await cut.InvokeAsync(() => cut.Find(".end-retry").Click());

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".end-row").Count));
        Assert.Empty(cut.FindAll("[role='alert']"));
    }

    // Over the network the sheet may be closed before it was read: the late answer must not put its keys back into the dock.
    [Fact]
    public async Task ASheetClosedWhileItIsRead_LeavesTheDockAlone()
    {
        var progress = new EnrollmentProgressView(EnrollmentId, LearningPathId, Guid.NewGuid(), "Active", s_enrolledAt, null, []);
        var answer = new TaskCompletionSource<EnrollmentProgressView>();
        RegisterClients(new FakeLearningPathClient(Steps()), new FakeEnrollmentClient(progress) { Reading = answer.Task });
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = Render<EnrollmentDetail>(p => p.Add(c => c.Enrollment, Item()));
        Assert.NotNull(dock.Current);

        await DisposeComponentsAsync();
        Assert.Null(dock.Current);
        answer.SetResult(progress);
        await Task.Yield();

        Assert.Null(dock.Current);
    }

    [Fact]
    public void AFailedReadTheHostShows_IsNotSaidTwice()
    {
        RegisterClients(new FakeLearningPathClient(Steps()), new FakeEnrollmentClient(new EnrollmentProgressView(EnrollmentId, LearningPathId, Guid.NewGuid(), "Active", s_enrolledAt, null, [])) { ReadFails = true });
        ScreenFailure host = _ => true;

        var cut = Render<EnrollmentDetail>(p => p.Add(c => c.Enrollment, Item()).AddCascadingValue(host));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[aria-busy='true']")));
        Assert.Empty(cut.FindAll("[role='alert']"));
    }

    private void RegisterClients(FakeLearningPathClient paths, FakeEnrollmentClient enrollments)
    {
        Services.AddSingleton<ILearningPathClient>(paths);
        Services.AddSingleton<IEnrollmentClient>(enrollments);
    }

    private sealed class FakeLearningPathClient(IReadOnlyList<PublishedStepDto> steps) : ILearningPathClient
    {
        public Task<PublishedLearningPathDto?> GetPublishedAsync(TenantId tenantId, string slug, CancellationToken ct)
            => Task.FromResult<PublishedLearningPathDto?>(null);

        public Task<FlowOS.BuildingBlocks.Application.Pagination.PagedResult<LearningPathListItemDto>> GetTenantPathsAsync(
            TenantId tenantId, FlowOS.Modules.LearningPaths.Domain.Aggregates.LearningPathStatus? statusFilter,
            FlowOS.BuildingBlocks.Application.Pagination.PageRequest page, CancellationToken ct)
            => Task.FromResult(FlowOS.BuildingBlocks.Application.Pagination.PagedResult<LearningPathListItemDto>.From([], 0, page));

        public Task<FlowOS.BuildingBlocks.Application.Pagination.PagedResult<LearningPathListItemDto>> GetOwnedPathsAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, FlowOS.Modules.LearningPaths.Domain.Aggregates.LearningPathStatus? statusFilter,
            FlowOS.BuildingBlocks.Application.Pagination.PageRequest page, CancellationToken ct)
            => Task.FromResult(FlowOS.BuildingBlocks.Application.Pagination.PagedResult<LearningPathListItemDto>.From([], 0, page));

        public Task<IReadOnlyList<LearningPathEnrollmentView>> GetEnrollmentsForPathAsync(TenantId tenantId, Guid learningPathId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<LearningPathEnrollmentView>>([]);

        public Task<IReadOnlyList<PublishedStepDto>?> GetStepsAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid learningPathId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<PublishedStepDto>?>(steps);

        // #5244's editor-write surface — not exercised here; this fake only serves EnrollmentDetail's
        // own read-only step list.
        public Task<LearningPathDetailDto?> GetAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> CreateAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, string slug, string title, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathFormSpec form, FlowOS.Modules.LearningPaths.Domain.ValueObjects.EnrollmentSubject? audience, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> SetDisciplinesAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> ChangeFormAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathFormSpec form, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> CreateAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, string slug, string title, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> AddStepAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, string title, Guid? contentPageId, bool isRequired,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> RemoveStepAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, Guid stepId, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> ReorderStepsAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, IReadOnlyList<Guid> orderedStepIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> PublishAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> UnpublishAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> ArchiveAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeEnrollmentClient(EnrollmentProgressView progress) : IEnrollmentClient
    {
        public bool ReadFails { get; set; }
        public Task<EnrollmentProgressView>? Reading { get; init; }
        public int MarkCallCount { get; private set; }
        public Guid? LastMarkedStepId { get; private set; }
        public EnrollmentProgressView? NextMarkResult { get; set; }
        public string? NextMarkThrows { get; set; }

        public bool WithdrawCalled { get; private set; }
        public Guid? LastWithdrawnEnrollmentId { get; private set; }
        public EnrollmentProgressView? NextWithdrawResult { get; set; }
        public string? NextWithdrawThrows { get; set; }
        public Task<EnrollmentProgressView>? Withdrawing { get; set; }

        public Task<StudentEnrollmentView> EnrolAsync(TenantId tenantId, Guid learningPathId, Guid clientId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<StudentEnrollmentView> EnrolIntoTeacherPlanAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherId, Guid learningPathId,
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId studentId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<EnrollmentProgressView> WithdrawAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid enrollmentId, CancellationToken ct)
        {
            WithdrawCalled = true;
            LastWithdrawnEnrollmentId = enrollmentId;
            if (NextWithdrawThrows is { } code)
                throw new InvalidOperationException(code);
            return Withdrawing ?? Task.FromResult(NextWithdrawResult ?? progress);
        }

        public Task<EnrollmentProgressView> MarkStepCompleteAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid enrollmentId, Guid stepId, CancellationToken ct)
        {
            MarkCallCount++;
            LastMarkedStepId = stepId;
            if (NextMarkThrows is { } code)
                throw new InvalidOperationException(code);
            return Task.FromResult(NextMarkResult ?? progress);
        }

        public Task<IReadOnlyList<StudentEnrollmentView>> GetStudentEnrollmentsAsync(TenantId tenantId, Guid clientId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudentEnrollmentView>>([]);

        public Task<EnrollmentProgressView> GetProgressAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid enrollmentId, CancellationToken ct)
            => ReadFails ? Task.FromException<EnrollmentProgressView>(new HttpRequestException("off")) : Reading ?? Task.FromResult(progress);

        public Task<IReadOnlyList<StudentEnrollmentSummary>> GetEnrollmentsForActorAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudentEnrollmentSummary>>([]);
    }
}
