// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.ContentHub;

namespace FlowOS.Web.LearningPaths;

public sealed class LearningPathStepContent : ILearningPathStepContent
{
    private readonly IContentAdminClient _studioContent;
    private readonly IPlatformContentAdminClient _teacherContent;

    public LearningPathStepContent(IContentAdminClient studioContent, IPlatformContentAdminClient teacherContent)
    {
        _studioContent = studioContent;
        _teacherContent = teacherContent;
    }

    public async Task<IReadOnlyList<StepContentOption>> GetPublishedAsync(PlanOwner owner, CancellationToken cancellationToken)
    {
        if (owner.Kind == PlanOwnerKind.Studio)
        {
            var pages = await _studioContent.GetAllPagesAsync(new TenantId(owner.Id), cancellationToken).ConfigureAwait(false);
            return [.. pages.Where(p => p.Status == nameof(ContentPageStatus.Published)).Select(p => new StepContentOption(p.Id, p.Title))];
        }

        var actorId = new PlatformActorId(owner.Id);
        var options = new List<StepContentOption>();
        for (var page = 1; ; page++)
        {
            var batch = await _teacherContent
                .GetPagesAsync(actorId, ContentPageStatus.Published, page, PageRequest.MaxPageSize, cancellationToken)
                .ConfigureAwait(false);
            options.AddRange(batch.Items.Select(p => new StepContentOption(p.Id, p.Title)));
            if (batch.Items.Count == 0 || options.Count >= batch.TotalCount)
                return options;
        }
    }

    public async Task<bool> IsInScopeAsync(PlanOwner owner, Guid contentPageId, CancellationToken cancellationToken)
    {
        if (owner.Kind == PlanOwnerKind.Studio)
            return await _studioContent.GetPageAsync(new TenantId(owner.Id), contentPageId, cancellationToken).ConfigureAwait(false) is not null;

        return await _teacherContent.GetPageAsync(new PlatformActorId(owner.Id), contentPageId, cancellationToken).ConfigureAwait(false) is not null;
    }
}
