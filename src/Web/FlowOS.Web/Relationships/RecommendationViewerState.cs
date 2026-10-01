// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

// Everything PractitionerDetail needs about the viewer, in one read when the sheet opens (the family's allowance for a
// per-viewer fact the feed row cannot carry): which studios they follow, and what they have already sent about this
// practitioner.
public sealed record RecommendationViewerState(
    IReadOnlyList<RecommendableStudio> Studios,
    IReadOnlyList<OwnRecommendationRow> Own)
{
    public static RecommendationViewerState Empty { get; } = new([], []);
}
