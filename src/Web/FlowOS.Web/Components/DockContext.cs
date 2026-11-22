// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;

namespace FlowOS.Web.Components;

// The actions + labels a surface hands to the contextual dock. Two shapes:
//   · editor/settings surfaces use the Close·[Guide]·Save triple (the save key lit via CanSave);
//   · other surfaces (e.g. the event detail, #2004) hand a variable `Keys` list instead, so the
//     dock morphs to arbitrary contextual actions — one dock, keys change by context, no button
//     clutter. When `Keys` is set FlowDock renders those and ignores the Close/Guide/Save triple.
public sealed record DockContext(
    // #5226 — an EventCallback, NOT a Func<Task>. FlowDock invokes this from its OWN click handler, so
    // Blazor re-renders FlowDock and not the body that supplied the delegate — the two are separate
    // subtrees and ShellDockState raises Changed on Enter/SetCanSave/ToggleGuide/Exit but not around a
    // save. With a Func<Task>, a body that refused a write and set an error line was never repainted:
    // the write was correctly rejected, the message was correctly set, and Save read as a dead button.
    // EventCallback closes that by construction — it calls StateHasChanged on its RECEIVER when the
    // handler completes — so a body cannot forget, which is what asking 26 bodies to remember meant.
    // Build one with EventCallback.Factory.Create(this, Handler); a dock with no save takes
    // EventCallback.Empty rather than a no-op lambda, which also makes "has no save" readable.
    EventCallback OnSave,
    string SaveLabel,
    Action OnClose,
    string CloseLabel,
    bool CloseEnabled = true,
    Action? OnGuide = null,
    string? GuideLabel = null,
    IReadOnlyList<DockKey>? Keys = null,
    // #8286 — a detail PANEL on a wide screen carries its own actions at the foot (board DeskStudents: «Ще · Записати на заняття», «без дока»), so
    // the contextual dock is not drawn from the desktop breakpoint up. Opt-in per surface; the keys stay in the dock for a phone, where the panel's bar is not drawn.
    bool HiddenOnDesktop = false,
    // #11012 (boards DetailGateClosed, DeskDetailGateClosed) — one passive line that stands where a key would: a surface whose action is not available says why, in the dock on a phone and in the foot of the panel from 768 px,
    // centred (D52-K20). It is the reason, never a control, and it is not a disabled key — a sheet that has a Note has no key it withholds.
    string? Note = null)
{
    /// <summary>The most keys a contextual dock holds: four (owner, 03.11, D52-K1 — it was three, owner 2026-10-21, until the round keys fitted a fourth). The drill-in exit key (DockRoles.Exit) and a page's own back key (DockRoles.PageBack) are not among them: «Назад» is not a key of the row.</summary>
    public const int MaxKeys = 4;

    /// <summary>How many keys this context puts in the dock: its <see cref="Keys"/> when it has them, otherwise the Close · [Guide] · Save triple — which is at most three by construction.</summary>
    public int KeyCount => Keys?.Count(k => k.Role is not (DockRoles.Exit or DockRoles.PageBack)) ?? 1 + (OnGuide is null ? 0 : 1) + 1;
}
