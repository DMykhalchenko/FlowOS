using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.ContentHub;
using FlowOS.Web.LearningPaths;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6305, DEC-146 (item 5 is DEC-154's) rule 3 — a step's lesson comes from the plan OWNER's pages, and the write path refuses
// any other, not only the picker. The two content clients are the module boundary, so they are doubles.
public sealed class LearningPathStepContentTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private readonly IContentAdminClient _studio = Substitute.For<IContentAdminClient>();
    private readonly IPlatformContentAdminClient _teacher = Substitute.For<IPlatformContentAdminClient>();

    private static ContentPageListItemDto Item(string title, string status = "Published") =>
        new(Guid.NewGuid(), title.ToLowerInvariant(), title, status, Now, Now);

    private static ContentPageDto Page(Guid id) =>
        new(id, "p", "P", [], null, null, null, "Published", Now, Now, Now);

    [Fact]
    public async Task TeacherPlan_ListsTheTeachersOwnPublishedPages_AcrossEveryPage()
    {
        var actor = PlatformActorId.From(Guid.NewGuid());
        var first = Enumerable.Range(0, PageRequest.MaxPageSize).Select(i => Item($"Lesson {i}")).ToList();
        var last = Item("Last lesson");
        _teacher.GetPagesAsync(actor, ContentPageStatus.Published, 1, PageRequest.MaxPageSize, Arg.Any<CancellationToken>())
            .Returns(new PagedResult<ContentPageListItemDto>(first, first.Count + 1, 1, PageRequest.MaxPageSize));
        _teacher.GetPagesAsync(actor, ContentPageStatus.Published, 2, PageRequest.MaxPageSize, Arg.Any<CancellationToken>())
            .Returns(new PagedResult<ContentPageListItemDto>([last], first.Count + 1, 2, PageRequest.MaxPageSize));

        var options = await new LearningPathStepContent(_studio, _teacher)
            .GetPublishedAsync(PlanOwner.Practitioner(actor), CancellationToken.None);

        Assert.Equal(PageRequest.MaxPageSize + 1, options.Count);
        Assert.Contains(options, o => o.Title == "Last lesson");
        await _studio.DidNotReceiveWithAnyArgs().GetAllPagesAsync(default, default);
    }

    [Fact]
    public async Task StudioPlan_ListsOnlyTheStudiosPublishedPages()
    {
        var tenant = TenantId.New();
        _studio.GetAllPagesAsync(tenant, Arg.Any<CancellationToken>())
            .Returns([Item("Timetable"), Item("Draft notes", "Draft")]);

        var options = await new LearningPathStepContent(_studio, _teacher)
            .GetPublishedAsync(PlanOwner.Studio(tenant), CancellationToken.None);

        Assert.Equal("Timetable", Assert.Single(options).Title);
    }

    [Fact]
    public async Task TeacherPlan_APageTheTeacherDoesNotOwn_IsOutOfScope()
    {
        var actor = PlatformActorId.From(Guid.NewGuid());
        var own = Guid.NewGuid();
        _teacher.GetPageAsync(actor, own, Arg.Any<CancellationToken>()).Returns(Page(own));
        var scope = new LearningPathStepContent(_studio, _teacher);

        Assert.True(await scope.IsInScopeAsync(PlanOwner.Practitioner(actor), own, CancellationToken.None));
        Assert.False(await scope.IsInScopeAsync(PlanOwner.Practitioner(actor), Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task AddStep_WithALessonOutsideTheOwnersScope_IsRefusedBeforeAnyWrite()
    {
        var outOfScope = Substitute.For<ILearningPathStepContent>();
        outOfScope.IsInScopeAsync(default, default, default).ReturnsForAnyArgs(false);
        var services = new ServiceCollection().AddSingleton(outOfScope).BuildServiceProvider();
        var client = new LearningPathClient(services.GetRequiredService<IServiceScopeFactory>());

        // AddStepHandler is deliberately NOT registered: reaching it would throw a DI error, not this key.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.AddStepAsync(
            PlanOwner.Practitioner(PlatformActorId.From(Guid.NewGuid())), Guid.NewGuid(), "Step",
            Guid.NewGuid(), null, false, CancellationToken.None));

        Assert.Equal("learning_path.step_content_out_of_scope", ex.Message);
    }
}
