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

    [Fact]
    public void ActiveEnrollment_OffersWithdrawAsADangerKey()
    {
        var progress = new EnrollmentProgressView(EnrollmentId, LearningPathId, Guid.NewGuid(), "Active",
            DateTimeOffset.UtcNow, null, [new StepProgressDto(RequiredStepId, true, false, null)]);
        RegisterClients(new FakeLearningPathClient(Steps()), new FakeEnrollmentClient(progress));

        var cut = Render<EnrollmentDetail>(p => p
            .Add(c => c.Enrollment, Item()));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Danger));
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Danger);
        Assert.Equal("Withdraw", key.Label);
        Assert.True(key.Enabled);
        Assert.NotEqual("back-arrow", key.IconName); // never shares a glyph with the exit key beside it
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
    public async Task WithdrawKey_OnSuccess_CallsWithdraw_AndRaisesOnResolved()
    {
        var progress = new EnrollmentProgressView(EnrollmentId, LearningPathId, Guid.NewGuid(), "Active",
            DateTimeOffset.UtcNow, null, [new StepProgressDto(RequiredStepId, true, false, null)]);
        var enrollmentClient = new FakeEnrollmentClient(progress);
        RegisterClients(new FakeLearningPathClient(Steps()), enrollmentClient);

        EnrollmentProgressView? resolved = null;
        var cut = Render<EnrollmentDetail>(p => p
            .Add(c => c.Enrollment, Item())
            .Add(c => c.OnResolved, r => resolved = r));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Danger));

        enrollmentClient.NextWithdrawResult = progress with { Status = "Withdrawn" };
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Danger);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.True(enrollmentClient.WithdrawCalled);
        Assert.Equal(EnrollmentId, enrollmentClient.LastWithdrawnEnrollmentId);
        // The state the store reports, never one the sheet inferred from "the call did not throw".
        Assert.Equal("Withdrawn", resolved?.Status);
    }

    [Fact]
    public async Task WithdrawKey_OnRefusal_RendersTheSheetsOwnError()
    {
        var progress = new EnrollmentProgressView(EnrollmentId, LearningPathId, Guid.NewGuid(), "Active",
            DateTimeOffset.UtcNow, null, [new StepProgressDto(RequiredStepId, true, false, null)]);
        var enrollmentClient = new FakeEnrollmentClient(progress) { NextWithdrawThrows = "enrollment.not_active" };
        RegisterClients(new FakeLearningPathClient(Steps()), enrollmentClient);

        var cut = Render<EnrollmentDetail>(p => p
            .Add(c => c.Enrollment, Item()));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Danger));

        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Danger);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".flow-inline-message-error")));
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
        public Task<LearningPathDetailDto> CreateAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, string slug, string title, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> AddStepAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, string title, Guid? contentPageId, Guid? classTypeId, bool isRequired,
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
        public int MarkCallCount { get; private set; }
        public Guid? LastMarkedStepId { get; private set; }
        public EnrollmentProgressView? NextMarkResult { get; set; }
        public string? NextMarkThrows { get; set; }

        public bool WithdrawCalled { get; private set; }
        public Guid? LastWithdrawnEnrollmentId { get; private set; }
        public EnrollmentProgressView? NextWithdrawResult { get; set; }
        public string? NextWithdrawThrows { get; set; }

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
            return Task.FromResult(NextWithdrawResult ?? progress);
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
            => Task.FromResult(progress);

        public Task<IReadOnlyList<StudentEnrollmentSummary>> GetEnrollmentsForActorAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudentEnrollmentSummary>>([]);
    }
}
