// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;

namespace FlowOS.Web.Components.Shared;

public enum FlowSwipeTone
{
    Positive,
    Destructive,
}

// One key behind a swiped row (D15-W2): a tinted tile, the positive one first, the destructive one in terracotta. The action is the same one the row's sheet offers (D15-W1).
public sealed record FlowSwipeKey(string Label, FlowSwipeTone Tone, EventCallback OnClick);
