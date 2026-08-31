// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// The navigation cue a FlowRing cell carries in a two-level ring (component-canon §6a-group, #4800).
//
// An enum rather than two more booleans beside Filled/Locked: the two states are mutually exclusive by
// construction — a cell cannot be both the way down into a section and the way back out of one — and a
// bool pair would leave that unsayable, so it would eventually be said.
//
// Not persisted anywhere (a ring cell is built per render from the resolved feed groups), so this enum
// carries none of the append-only ordinal constraint AGENTS.md puts on stored enums.
public enum FlowRingCue
{
    None = 0,

    // A section cell: activating it descends into that section's own cells. Chevron AFTER the label.
    Section = 1,

    // The parent cell a section ring wraps THROUGH: activating it returns to the top ring without
    // changing what is on screen. Chevron BEFORE the label.
    Parent = 2,
}
