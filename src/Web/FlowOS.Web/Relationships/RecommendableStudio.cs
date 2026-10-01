// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

// A studio the viewer follows — the only studios the recommend step offers. StudioId is the tenant id as a Guid: the
// Web layer hands it back to the command, which re-checks the follow edge server-side (a UI list is not a check).
public sealed record RecommendableStudio(Guid StudioId, string Name);
