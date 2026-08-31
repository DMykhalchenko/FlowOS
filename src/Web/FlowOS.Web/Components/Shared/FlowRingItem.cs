// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// One cell of a FlowRing (component-canon §4a/§6a). Identity + label, plus the optional extras the
// two ring surfaces layer on top of the shared geometry: a Count badge (feed), a Filled ✓ marker,
// and a Locked sibling that shows the lock glyph and is inert.
//
// Each decoration belongs to the cell whose DATA carries it, active or peeking — this comment used to
// say "on the active cell" for the first two, and the component was built to match it, which is the
// #3992 defect: a peeking group could not show that it had items. The active/peek difference is tone
// (FlowRing.razor.css), never presence.
//
// Cue is the one decoration that is NOT about the cell's own data but about where it leads — the
// two-level ring's descend/return marks (§6a-group, #4800). It follows the same per-cell, tone-not-
// presence rule as the rest: a peeking section still shows that it opens.
public sealed record FlowRingItem(
    string Id,
    string Label,
    int? Count = null,
    bool Filled = false,
    bool Locked = false,
    FlowRingCue Cue = FlowRingCue.None);
