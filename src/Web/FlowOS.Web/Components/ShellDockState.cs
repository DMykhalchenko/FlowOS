// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;

namespace FlowOS.Web.Components;

// Contextual nav-dock (page-canon §shell, component-canon §contextual dock): while a settings/editor
// surface is open, the three nav keys (Feed·Calendar·Profile) are replaced by Close·Guide·Save.
// The page Enter()s the context on init and Exit()s on dispose; MainLayout consumes Changed to drive
// FlowDock. Scoped per circuit, like ShellGateState.
public sealed class ShellDockState
{
    private readonly NavigationManager _nav;

    // The route path that owned the dock when it was Enter()ed — its query is dropped so a same-page
    // ?active swap keeps the dock. Used by ExitIfForeign to tell "a dock the previous surface leaked"
    // from "the dock the destination surface just set for itself" (#2822).
    private string? _originPath;

    public ShellDockState(NavigationManager nav) => _nav = nav;

    public DockContext? Current { get; private set; }
    public bool ContextActive => Current is not null;
    public bool CanSave { get; private set; }
    public bool GuideOpen { get; private set; }

    public event Action? Changed;

    // Dock return-to-anchor (#2904): the Стрічка dock key raises this when tapped while already on
    // /me/feed (a same-page nav is a no-op), and FeedPage handles it by re-centring the ring on
    // «Актуальне» and scrolling the drum to «зараз» — the «tap active tab = go home» convention. Distinct
    // from Changed (the contextual-dock re-render signal); this is a one-shot action, carries no state.
    public event Action? FeedHomeRequested;

    public void RequestFeedHome() => FeedHomeRequested?.Invoke();

    public void Enter(DockContext context)
    {
        Current = context;
        _originPath = CurrentPath();
        CanSave = false;
        GuideOpen = false;
        Changed?.Invoke();
    }

    public void SetCanSave(bool canSave)
    {
        if (canSave == CanSave)
            return;
        CanSave = canSave;
        Changed?.Invoke();
    }

    public void ToggleGuide()
    {
        GuideOpen = !GuideOpen;
        Changed?.Invoke();
    }

    public void Exit()
    {
        if (Current is null)
            return;
        Current = null;
        _originPath = null;
        CanSave = false;
        GuideOpen = false;
        Changed?.Invoke();
    }

    // The shell drops a leaked dock on navigation (#2654) — but ONLY one that belongs to a surface we
    // have left. A blanket Exit() here also wiped the dock the DESTINATION surface had just Enter()ed
    // for itself, because MainLayout's LocationChanged handler and the new surface's OnInitialized race,
    // and the Exit landed last (nav-dock instead of Save/Close — #2822, reproduced: dock present on a
    // fresh load, gone after an in-app click-navigation). Comparing the dock's origin path to where we
    // are now makes the outcome order-independent: if the active dock was set BY this very route it
    // stays; if it was left behind by a route we navigated away from, it goes.
    public void ExitIfForeign()
    {
        if (Current is null)
            return;
        if (string.Equals(_originPath, CurrentPath(), StringComparison.OrdinalIgnoreCase))
            return;
        Exit();
    }

    private string CurrentPath()
    {
        var relative = _nav.ToBaseRelativePath(_nav.Uri);
        var queryStart = relative.IndexOf('?');
        return queryStart < 0 ? relative : relative[..queryStart];
    }
}
