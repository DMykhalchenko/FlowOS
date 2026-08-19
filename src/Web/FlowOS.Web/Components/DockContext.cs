// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// The actions + labels a surface hands to the contextual dock. Two shapes:
//   · editor/settings surfaces use the Close·[Guide]·Save triple (the save key lit via CanSave);
//   · other surfaces (e.g. the event detail, #2004) hand a variable `Keys` list instead, so the
//     dock morphs to arbitrary contextual actions — one dock, keys change by context, no button
//     clutter. When `Keys` is set FlowDock renders those and ignores the Close/Guide/Save triple.
public sealed record DockContext(
    Func<Task> OnSave,
    string SaveLabel,
    Action OnClose,
    string CloseLabel,
    bool CloseEnabled = true,
    Action? OnGuide = null,
    string? GuideLabel = null,
    IReadOnlyList<DockKey>? Keys = null);
