// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

// TRC-COLLAB-RECOMMEND-001 (#6779) — the student entry point: RecommendCollaborationCommand (#6775) had no caller
// until this. Every method takes the viewer's id from the authenticated principal at the call site, never from a form.
public interface ICollaborationRecommendationClient
{
    // The studios the viewer follows (each with its name) and their own recommendations about THIS practitioner,
    // newest first. A studio that no longer resolves is left out rather than shown as an id.
    Task<RecommendationViewerState> GetViewerStateAsync(
        PlatformActorId viewer, PlatformActorId practitioner, CancellationToken cancellationToken);

    // Refusals surface as InvalidOperationException carrying a dot-namespaced code, which the caller localizes.
    Task RecommendAsync(
        PlatformActorId recommender,
        RecommendationDirection direction,
        PlatformActorId practitioner,
        TenantId studio,
        string? note,
        CancellationToken cancellationToken);
}
