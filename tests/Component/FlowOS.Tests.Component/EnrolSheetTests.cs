using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.LearningPaths;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #5245 — EnrolSheet, the create counterpart of EnrollmentDetail. What must hold: the client is ALWAYS
// locked (no picker — this sheet has no dual mode, unlike RecordPaymentSheet), the path list is the
// tenant's PUBLISHED paths only, and «Записати» stays disabled until one is chosen.
public sealed class EnrolSheetTests : FlowOSTestContext
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly ClientDto Client = new(
        Guid.NewGuid(), "Марта", "Дорошенко", null, null, "Active", true, false);
    private static readonly Guid PathId = Guid.NewGuid();
    private static readonly DateTimeOffset Stamp = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private static IReadOnlyList<LearningPathListItemDto> Paths() =>
    [
        new(PathId, "yoga-101", "Yoga for beginners", "Published", 3, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow),
    ];

    [Fact]
    public void RendersTheClientLocked_NeverAPicker()
    {
        RegisterClients(new FakeLearningPathClient(Paths()), new FakeEnrollmentClient());

        var cut = Render<EnrolSheet>(p => p
            .Add(c => c.TenantId, Tenant.Value)
            .Add(c => c.PresetClient, Client));

        Assert.Contains("Марта", cut.Find(".es-client-locked-name").TextContent);
        Assert.Empty(cut.FindAll("input")); // no FlowClientPicker search field anywhere in the body
    }

    [Fact]
    public void RecordKey_StaysDisabledUntilAPathIsChosen()
    {
        RegisterClients(new FakeLearningPathClient(Paths()), new FakeEnrollmentClient());

        var cut = Render<EnrolSheet>(p => p
            .Add(c => c.TenantId, Tenant.Value)
            .Add(c => c.PresetClient, Client));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".es-opt")));

        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        Assert.False(key.Enabled);

        cut.Find(".es-opt").Click();

        key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        Assert.True(key.Enabled);
    }

    [Fact]
    public async Task RecordKey_OnSuccess_CallsEnrol_AndRaisesOnEnrolled()
    {
        var enrollmentClient = new FakeEnrollmentClient();
        RegisterClients(new FakeLearningPathClient(Paths()), enrollmentClient);

        var enrolled = false;
        var cut = Render<EnrolSheet>(p => p
            .Add(c => c.TenantId, Tenant.Value)
            .Add(c => c.PresetClient, Client)
            .Add(c => c.OnEnrolled, () => enrolled = true));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".es-opt")));
        await cut.InvokeAsync(() => cut.Find(".es-opt").Click());

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.True(enrollmentClient.EnrolCalled);
        Assert.Equal(Client.Id, enrollmentClient.LastClientId);
        Assert.Equal(PathId, enrollmentClient.LastLearningPathId);
        Assert.True(enrolled);
    }

    [Fact]
    public async Task RecordKey_OnRefusal_RendersTheLocalizedError()
    {
        var enrollmentClient = new FakeEnrollmentClient { NextEnrolThrows = "enrollment.already_enrolled" };
        RegisterClients(new FakeLearningPathClient(Paths()), enrollmentClient);

        var cut = Render<EnrolSheet>(p => p
            .Add(c => c.TenantId, Tenant.Value)
            .Add(c => c.PresetClient, Client));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".es-opt")));
        await cut.InvokeAsync(() => cut.Find(".es-opt").Click());

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".flow-inline-message-error")));
    }

    [Fact]
    public void APlanMadeForOneStudent_IsOfferedForThatStudentOnly()
    {
        var forThisClient = Guid.NewGuid();
        var forAnother = Guid.NewGuid();
        var paths = new List<LearningPathListItemDto>(Paths())
        {
            new(forThisClient, "english-b1", "Англійська B1", "Published", 3, Stamp, Stamp,
                Audience: FlowOS.Modules.LearningPaths.Domain.ValueObjects.EnrollmentSubject.OfClient(Client.Id)),
            new(forAnother, "english-c1", "Англійська C1", "Published", 3, Stamp, Stamp,
                Audience: FlowOS.Modules.LearningPaths.Domain.ValueObjects.EnrollmentSubject.OfClient(Guid.NewGuid())),
        };
        RegisterClients(new FakeLearningPathClient(paths), new FakeEnrollmentClient());

        var cut = Render<EnrolSheet>(p => p
            .Add(c => c.TenantId, Tenant.Value)
            .Add(c => c.PresetClient, Client));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".es-opt").Count));
        var text = cut.Markup;
        Assert.Contains("Yoga for beginners", text);
        Assert.Contains("Англійська B1", text);
        Assert.DoesNotContain("Англійська C1", text);
    }

    [Fact]
    public void NoPublishedPaths_RendersTheEmptyState_NotAnEmptyRadiogroup()
    {
        RegisterClients(new FakeLearningPathClient([]), new FakeEnrollmentClient());

        var cut = Render<EnrolSheet>(p => p
            .Add(c => c.TenantId, Tenant.Value)
            .Add(c => c.PresetClient, Client));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".es-opt")));
        Assert.Single(cut.FindAll(".es-empty"));
    }

    private void RegisterClients(FakeLearningPathClient paths, FakeEnrollmentClient enrollments)
    {
        Services.AddSingleton<ILearningPathClient>(paths);
        Services.AddSingleton<IEnrollmentClient>(enrollments);
    }

    private sealed class FakeLearningPathClient(IReadOnlyList<LearningPathListItemDto> paths) : ILearningPathClient
    {
        public Task<PublishedLearningPathDto?> GetPublishedAsync(TenantId tenantId, string slug, CancellationToken ct)
            => Task.FromResult<PublishedLearningPathDto?>(null);

        public Task<PagedResult<LearningPathListItemDto>> GetTenantPathsAsync(
            TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken ct)
        {
            Assert.Equal(LearningPathStatus.Published, statusFilter);
            return Task.FromResult(PagedResult<LearningPathListItemDto>.From(paths, paths.Count, page));
        }

        public Task<PagedResult<LearningPathListItemDto>> GetOwnedPathsAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, LearningPathStatus? statusFilter, PageRequest page, CancellationToken ct)
            => Task.FromResult(PagedResult<LearningPathListItemDto>.From(paths, paths.Count, page));

        public Task<IReadOnlyList<LearningPathEnrollmentView>> GetEnrollmentsForPathAsync(TenantId tenantId, Guid learningPathId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<LearningPathEnrollmentView>>([]);

        public Task<IReadOnlyList<PublishedStepDto>?> GetStepsAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid learningPathId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<PublishedStepDto>?>([]);

        public Task<LearningPathDetailDto?> GetAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> CreateAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, string slug, string title, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathFormSpec form, FlowOS.Modules.LearningPaths.Domain.ValueObjects.EnrollmentSubject? audience, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> SetDisciplinesAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> ChangeFormAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathFormSpec form, CancellationToken cancellationToken) => throw new NotSupportedException();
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

    private sealed class FakeEnrollmentClient : IEnrollmentClient
    {
        public bool EnrolCalled { get; private set; }
        public Guid? LastClientId { get; private set; }
        public Guid? LastLearningPathId { get; private set; }
        public string? NextEnrolThrows { get; set; }

        public Task<StudentEnrollmentView> EnrolAsync(TenantId tenantId, Guid learningPathId, Guid clientId, CancellationToken ct)
        {
            EnrolCalled = true;
            LastLearningPathId = learningPathId;
            LastClientId = clientId;
            if (NextEnrolThrows is { } code)
                throw new InvalidOperationException(code);
            return Task.FromResult(new StudentEnrollmentView(Guid.NewGuid(), learningPathId, "Active", DateTimeOffset.UtcNow, null, 3, 0));
        }

        public Task<StudentEnrollmentView> EnrolIntoTeacherPlanAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherId, Guid learningPathId,
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId studentId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<EnrollmentProgressView> WithdrawAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid enrollmentId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<EnrollmentProgressView> MarkStepCompleteAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid enrollmentId, Guid stepId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<StudentEnrollmentView>> GetStudentEnrollmentsAsync(TenantId tenantId, Guid clientId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudentEnrollmentView>>([]);

        public Task<EnrollmentProgressView> GetProgressAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid enrollmentId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<StudentEnrollmentSummary>> GetEnrollmentsForActorAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudentEnrollmentSummary>>([]);
    }
}
