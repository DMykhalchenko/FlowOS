// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// The section a ring cell belongs to in a two-level ring (component-canon §6a-group, #4800) — its id
// and its already-localized label.
//
// Carried on the CELL rather than passed as a separate taxonomy list, because the order the sections
// appear in is already the order their cells appear in: FeedGroupPolicy emits each section's cells
// contiguously, in top-ring order, so the adapter recovers both levels from one list and there is no
// second structure that can disagree with the first.
public sealed record FlowRingSection(string Id, string Label);
