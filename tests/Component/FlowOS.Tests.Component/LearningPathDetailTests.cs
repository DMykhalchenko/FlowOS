using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.LearningPaths;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6556 — «Редагувати» is a navigation to the editor, and which editor is the plan OWNER's: a studio-less
// teacher's own plan cannot open the Host-only /admin/learning-paths/* route.
public sealed class LearningPathDetailTests : FlowOSTestContext
{
    private static readonly Guid PathId = Guid.NewGuid();

    public LearningPathDetailTests() => Services.AddSingleton<ILearningPathClient>(new FakeLearningPathClient());

    [Theory]
    [InlineData(PlanOwnerKind.Studio, "/admin/learning-paths/")]
    [InlineData(PlanOwnerKind.Practitioner, "/practitioner/learning-paths/")]
    public async Task Edit_NavigatesToTheEditorOfThePlansOwner(PlanOwnerKind ownerKind, string routeBase)
    {
        var item = new LearningPathFeedItem(
            new LearningPathListItemDto(PathId, "yoga", "Yoga", "Draft", 1, null, DateTimeOffset.UtcNow), "Draft", "1 step");
        var cut = Render<LearningPathDetail>(p => p
            .Add(c => c.Path, item)
            .Add(c => c.TenantId, Guid.Empty)
            .Add(c => c.OwnerKind, ownerKind));
        var dock = Services.GetRequiredService<ShellDockState>();

        await cut.InvokeAsync(() => Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary).OnClick.InvokeAsync());

        Assert.EndsWith($"{routeBase}{PathId}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // #6726 — the curriculum's state is the sheet's one badge, no longer a pill inside the hero's eyebrow.
    [Theory]
    [InlineData("Draft", "Чернетка", "wait")]
    [InlineData("Published", "Опубліковано", "ok")]
    [InlineData("Archived", "В архіві", "term")]
    public void Status_IsTheOneBadge_ShowsTheLocalizedLabel_ToneFollowingTheState(string status, string label, string tone)
    {
        var item = new LearningPathFeedItem(
            new LearningPathListItemDto(PathId, "yoga", "Yoga", status, 1, null, DateTimeOffset.UtcNow), label, "1 step");
        var cut = Render<LearningPathDetail>(p => p
            .Add(c => c.Path, item)
            .Add(c => c.TenantId, Guid.Empty)
            .Add(c => c.OwnerKind, PlanOwnerKind.Studio));

        var badge = Assert.Single(cut.FindAll(".lpd-badge"));
        Assert.Contains($"lpd-badge--{tone}", badge.ClassList);
        Assert.Equal(label, badge.TextContent.Trim());
        Assert.Empty(cut.FindAll(".lpd-pill"));
    }

    private sealed class FakeLearningPathClient : ILearningPathClient
    {
        public Task<PublishedLearningPathDto?> GetPublishedAsync(TenantId tenantId, string slug, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<LearningPathListItemDto>> GetTenantPathsAsync(TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<LearningPathListItemDto>> GetOwnedPathsAsync(PlanOwner owner, LearningPathStatus? statusFilter, PageRequest page, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<LearningPathEnrollmentView>> GetEnrollmentsForPathAsync(TenantId tenantId, Guid learningPathId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<LearningPathEnrollmentView>>([]);
        public Task<IReadOnlyList<PublishedStepDto>?> GetStepsAsync(PlanOwner owner, Guid learningPathId, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto?> GetAsync(PlanOwner owner, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> CreateAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, string slug, string title, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathFormSpec form, FlowOS.Modules.LearningPaths.Domain.ValueObjects.EnrollmentSubject? audience, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> SetDisciplinesAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> ChangeFormAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathFormSpec form, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> CreateAsync(PlanOwner owner, string slug, string title, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> AddStepAsync(PlanOwner owner, Guid pathId, string title, Guid? contentPageId, Guid? classTypeId, bool isRequired, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> RemoveStepAsync(PlanOwner owner, Guid pathId, Guid stepId, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> ReorderStepsAsync(PlanOwner owner, Guid pathId, IReadOnlyList<Guid> orderedStepIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> PublishAsync(PlanOwner owner, Guid pathId, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> UnpublishAsync(PlanOwner owner, Guid pathId, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> ArchiveAsync(PlanOwner owner, Guid pathId, CancellationToken ct) => throw new NotSupportedException();
    }
}
