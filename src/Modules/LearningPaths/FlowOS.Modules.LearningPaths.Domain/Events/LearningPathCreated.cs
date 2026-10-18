// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Domain.Events;

public sealed record LearningPathCreated(
    TenantId? TenantId, PlanOwner Owner, LearningPathId PathId, string Slug, string Title, DateTimeOffset OccurredAt)
    : ICarriesPersonalData
{
    // #6305, DEC-146 (item 5 is DEC-154's) — a teacher plan is the teacher's own authored work, so it belongs in their export.
    // A studio plan is about no person (its owner is a tenant), so it describes nothing.
    public void Describe(IPersonalDataWriter writer)
    {
        if (Owner.Kind != PlanOwnerKind.Practitioner)
            return;

        writer.About(PersonalDataSubject.Actor(new PlatformActorId(Owner.Id)), "learning_paths.plan")
              .Field("learning_path_id", PathId.Value.ToString())
              .Field("title", Title)
              .Field("slug", Slug)
              .Field("created_at", OccurredAt);
    }
}
