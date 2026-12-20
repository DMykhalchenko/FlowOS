// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;

namespace FlowOS.Web.Components.Shared;

public enum FlowSwipeTone
{
    Positive,
    Destructive,

    /// <summary>A quiet action that is neither the main one nor destructive — «Без звуку» on a team chat (board SwipeConvos).</summary>
    Quiet,
}

/// <summary>The line glyph drawn above the label of a key whose board draws one (SwipeConvos); a key with none is a plain label.</summary>
public enum FlowSwipeGlyph
{
    None,
    Check,
    BellOff,
}

// One key behind a swiped row (D15-W2): a tinted tile, the positive one first, the destructive one in terracotta. The action is the same one the row's sheet offers (D15-W1).
// `Solid` is the look of the conversation list (board SwipeConvos, owner 03.11): a filled tile with a glyph above the label — every other list keeps the tinted tile.
public sealed record FlowSwipeKey(string Label, FlowSwipeTone Tone, EventCallback OnClick, FlowSwipeGlyph Glyph = FlowSwipeGlyph.None, bool Solid = false);
