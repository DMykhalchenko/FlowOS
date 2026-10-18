// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #6764 — a published learning plan with its steps, for either owner kind (DEC-146 (item 5 is DEC-154's)). Steps carry no
// content page and no class type: both are optional on the domain, and a seed that invented the pages
// they would point at would be seeding the content hub through the back door.
internal static class DemoLearningPlans
{
    internal readonly record struct Plan(LearningPathId Id, IReadOnlyList<StepId> Steps);

    internal static async Task<Plan> CreatePublishedAsync(
        IServiceProvider services, PlanOwner owner, string slug, string title,
        IReadOnlyList<string> stepTitles, CancellationToken cancellationToken)
    {
        var created = await services.GetRequiredService<CreateLearningPathHandler>()
            .HandleAsync(new CreateLearningPathCommand(owner, slug, title), cancellationToken).ConfigureAwait(false);
        var pathId = new LearningPathId(created.Id);

        var addStep = services.GetRequiredService<AddStepHandler>();
        FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto? detail = null;
        foreach (var stepTitle in stepTitles)
            detail = await addStep
                .HandleAsync(new AddStepCommand(owner, pathId, stepTitle, ContentPageId: null, ClassTypeId: null, IsRequired: true),
                    cancellationToken)
                .ConfigureAwait(false);

        await services.GetRequiredService<PublishLearningPathHandler>()
            .HandleAsync(new PublishLearningPathCommand(owner, pathId), cancellationToken).ConfigureAwait(false);

        return new Plan(pathId, [.. detail!.Steps.Select(s => new StepId(s.Id))]);
    }
}
