// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Student;

// Student follow of a teacher (actor edge) or a studio (tenant edge). Backs the «Мої вчителі» (#2061b1)
// and «Мої студії» (#2061b2) lenses; silent one-tap toggles, no confirmation (Smith's call). The
// Establish/Sever handlers are idempotent.
public interface IFollowClient
{
    Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken);
    Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken);
    Task<bool> IsFollowingStudioAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken);
    Task SetFollowingStudioAsync(PlatformActorId student, TenantId studio, bool follow, CancellationToken cancellationToken);

    // Generalized actor→actor follow (#2189, FollowEdge) — any follower to any followed actor.
    Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken);
    Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken);

    // Does this actor follow ANYONE at all — an actor or a studio (#2781)? Window-independent, used to tell
    // an empty «Обране» apart: follows nobody (→ find practitioners) vs follows people who are simply quiet.
    Task<bool> FollowsAnyoneAsync(PlatformActorId follower, CancellationToken cancellationToken);

}
