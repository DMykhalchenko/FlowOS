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
    // A KNOWN over-limit surface, named: «<surface> — #<issue>» (owner 2026-10-21, boards: a contextual dock holds at most three keys). The limit is the code's, not the CSS's — keys are
    // never cut silently — so a surface that cannot yet meet it says so here, with the task that will, and the architecture guard counts these so the list only shrinks. Null = no waiver.
    string? OverLimitWaiver = null)
{
    /// <summary>The most keys a contextual dock holds (owner, 2026-10-21; boards EventOwner, EventTeacher, RentRequest, HostingRequest, EditOverview).</summary>
    public const int MaxKeys = 3;

    /// <summary>How many keys this context puts in the dock: its <see cref="Keys"/> when it has them, otherwise the Close · [Guide] · Save triple — which is at most three by construction.</summary>
    public int KeyCount => Keys?.Count ?? 1 + (OnGuide is null ? 0 : 1) + 1;
}
