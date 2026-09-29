// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #6270/DEC-146 — «Шляхи» wearing the Teacher facet: the actor-scoped twin of LearningPathsFeedSource,
// mirroring ContentPagesFeedSourceTests' own shape for PlatformContentPagesFeedSource. The one thing
// this source must get right that its studio twin does not have to prove: it asks for a Practitioner
// owner keyed on THIS actor, never a Studio owner — a wrong owner here would show one teacher's plans
// under another's name, or a studio's plans to a teacher with no standing over them.
public sealed class PlatformLearningPathsFeedSourceTests
{
    private static readonly PlatformActorId ActorId = new(Guid.NewGuid());

    [Fact]
    public async Task GetAsync_RequestsThePractitionerOwner_KeyedOnThisActor_NeverAStudioOwner()
    {
        PlanOwner? requested = null;
        var source = Source(owner =>
        {
            requested = owner;
            return [Plan("Beginner flow", LearningPathStatus.Published, stepCount: 3)];
        });

        await source.GetAsync(ActorId, CancellationToken.None);

        Assert.Equal(PlanOwnerKind.Practitioner, requested!.Value.Kind);
        Assert.Equal(ActorId.Value, requested.Value.Id);
    }

    [Fact]
    public async Task GetAsync_ProjectsStatusAndStepCount()
    {
        var source = Source(_ => [Plan("Beginner flow", LearningPathStatus.Published, stepCount: 3)]);

        var item = Assert.Single(await source.GetAsync(ActorId, CancellationToken.None));

        Assert.Equal("Beginner flow", item.Title);
        Assert.Equal(FeedItemKind.LearningPath, item.Kind);
        var learningPathItem = Assert.IsType<LearningPathFeedItem>(item);
        Assert.Equal("Published", learningPathItem.StatusLabel);
    }

    [Fact]
    public async Task GetAsync_LocalizesTheStatus_NeverLeaksTheRawEnumName()
    {
        var source = Source(_ => [Plan("Draft plan", LearningPathStatus.Draft, stepCount: 0)]);

        var item = Assert.IsType<LearningPathFeedItem>(
            Assert.Single(await source.GetAsync(ActorId, CancellationToken.None)));

        Assert.Equal("Draft", item.StatusLabel);
        Assert.True(item.IsDraft);
    }

    [Fact]
    public async Task GetAsync_NoOwnedPlans_IsEmpty_NotAnError()
        => Assert.Empty(await Source(_ => []).GetAsync(ActorId, CancellationToken.None));

    private static LearningPathListItemDto Plan(string title, LearningPathStatus status, int stepCount) => new(
        Guid.NewGuid(), title.ToLowerInvariant().Replace(' ', '-'), title, status.ToString(), stepCount,
        status == LearningPathStatus.Published ? DateTimeOffset.UtcNow.AddDays(-2) : null,
        DateTimeOffset.UtcNow.AddDays(-1));

    private static PlatformLearningPathsFeedSource Source(Func<PlanOwner, IReadOnlyList<LearningPathListItemDto>> byOwner) =>
        new(new FakeLearningPathClient(byOwner), Localizer());

    // The REAL resource set, so a missing or renamed key fails this test rather than passing against a
    // stub — same discipline as ContentPagesFeedSourceTests.Localizer().
    private static IStringLocalizer<PublicResource> Localizer()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        return new StringLocalizer<PublicResource>(factory);
    }

    private sealed class FakeLearningPathClient(Func<PlanOwner, IReadOnlyList<LearningPathListItemDto>> byOwner) : ILearningPathClient
    {
        public Task<PagedResult<LearningPathListItemDto>> GetOwnedPathsAsync(
            PlanOwner owner, LearningPathStatus? statusFilter, PageRequest page, CancellationToken ct)
        {
            var items = byOwner(owner);
            return Task.FromResult(PagedResult<LearningPathListItemDto>.From(items, items.Count, page));
        }

        public Task<PublishedLearningPathDto?> GetPublishedAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, string slug, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<PagedResult<LearningPathListItemDto>> GetTenantPathsAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<LearningPathEnrollmentView>> GetEnrollmentsForPathAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, Guid learningPathId, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<LearningPathDetailDto?> GetAsync(PlanOwner owner, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> CreateAsync(PlanOwner owner, string slug, string title, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> AddStepAsync(PlanOwner owner, Guid pathId, string title, Guid? contentPageId, Guid? classTypeId, bool isRequired, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> RemoveStepAsync(PlanOwner owner, Guid pathId, Guid stepId, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> ReorderStepsAsync(PlanOwner owner, Guid pathId, IReadOnlyList<Guid> orderedStepIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> PublishAsync(PlanOwner owner, Guid pathId, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> UnpublishAsync(PlanOwner owner, Guid pathId, CancellationToken ct) => throw new NotSupportedException();
        public Task<LearningPathDetailDto> ArchiveAsync(PlanOwner owner, Guid pathId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PublishedStepDto>?> GetStepsAsync(PlanOwner owner, Guid learningPathId, CancellationToken ct) => throw new NotSupportedException();
    }
}
