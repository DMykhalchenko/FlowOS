// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Components;

// Contextual nav-dock (page-canon §shell, component-canon §contextual dock): while a settings/editor
// surface is open, the three nav keys (Workspace·Calendar·Profile) are replaced by Close·Guide·Save.
// The page Enter()s the context on init and Exit()s on dispose; MainLayout consumes Changed to drive
// FlowDock. Scoped per circuit, like ShellGateState.
public sealed class ShellDockState
{
    private readonly NavigationManager _nav;

    // The route path that owned the dock when it was Enter()ed — its query is dropped so a same-page
    // ?active swap keeps the dock. Used by ExitIfForeign to tell "a dock the previous surface leaked"
    // from "the dock the destination surface just set for itself" (#2822).
    private string? _originPath;

    // #5563 — a token identifying WHICH Enter() a surface's own Exit() call is allowed to undo. Two
    // bodies sharing one @switch on the same page (e.g. EditProfilePage's Основне/Соцмережі/Галерея)
    // are siblings, not a navigation: Blazor builds the NEW body's OnInitialized (Enter) BEFORE it
    // disposes the OLD one (Exit), so a parameterless Exit() had no way to tell "my own context" from
    // "the context a sibling just entered a moment ago" and cleared it regardless — every tab switch
    // after the first left the dock in its default nav-key state, permanently, because the NEXT Enter
    // was itself then clobbered by the THEN-disposing sibling. Reproduced live: Основне → Соцмережі
    // loses Закрити/Зберегти and no later switch brings it back.
    private int _token;
    private int _issued;
    private (DockContext Context, int Token, bool CanSave)? _under;

    private readonly ILogger<ShellDockState>? _logger;

    // Outside Development (Staging, Production) an over-limit dock is logged, never thrown: a person must not lose a screen to a rule a developer should have met. Built with no environment
    // (a unit test constructing it directly) it is strict, which is what makes every test that opens a surface a check of the limit.
    private readonly bool _strict;

    public ShellDockState(NavigationManager nav, ILogger<ShellDockState>? logger = null, IHostEnvironment? environment = null)
    {
        _nav = nav;
        _logger = logger;
        _strict = environment is null || environment.IsDevelopment();
    }

    // Owner, 2026-10-21: a contextual dock holds at most DockContext.MaxKeys keys — keys the pill cannot fit are pushed off its edges and cannot be pressed. The limit is held HERE, by the code,
    // not by the CSS cutting keys silently; a surface that cannot yet meet it names itself in OverLimitWaiver with the task that will, and the architecture guard counts those.
    private void EnforceKeyLimit(DockContext context)
    {
        if (context.KeyCount <= DockContext.MaxKeys)
            return;

        var labels = string.Join(" · ", (context.Keys ?? []).Select(k => k.Label));
        if (context.OverLimitWaiver is { } waiver)
        {
            _logger?.LogWarning("Dock with {Count} keys (limit {Max}) entered under a waiver ({Waiver}): {Labels}", context.KeyCount, DockContext.MaxKeys, waiver, labels);
            return;
        }

        _logger?.LogError("Dock with {Count} keys (limit {Max}) entered: {Labels}", context.KeyCount, DockContext.MaxKeys, labels);
        if (_strict)
            throw new InvalidOperationException($"dock.too_many_keys: {context.KeyCount} keys (limit {DockContext.MaxKeys}): {labels}");
    }

    public DockContext? Current { get; private set; }
    public bool ContextActive => Current is not null;
    public bool CanSave { get; private set; }
    public bool GuideOpen { get; private set; }

    public event Action? Changed;

    /// Returns a token — hand it back to <see cref="Exit"/> (typically from <c>Dispose</c>) so a stale
    /// exit from a sibling that has since been superseded cannot clear a newer Enter().
    public int Enter(DockContext context)
    {
        EnforceKeyLimit(context);
        var token = ++_issued;
        _token = token;
        _under = null;
        Current = context;
        _originPath = CurrentPath();
        CanSave = false;
        GuideOpen = false;
        Changed?.Invoke();
        return token;
    }

    /// A surface that covers another one for a while (a sheet over a wizard) enters OVER it: the dock is not a stack, so the covered context is kept here and
    /// handed back, with its own token and its «can save» state, when the covering surface exits. If the covered surface exits FIRST (the page is left with the
    /// sheet still open) its Exit(token) drops the kept context, so the later exit of the sheet leaves the dock empty instead of resurrecting one nobody owns. ONE level only: a second EnterOver replaces what was kept, so a sheet opened over a sheet would lose the surface beneath both — no such surface exists yet.
    public int EnterOver(DockContext context)
    {
        EnforceKeyLimit(context);
        (DockContext, int, bool)? under = Current is null ? null : (Current, _token, CanSave);
        var token = Enter(context);
        _under = under;
        return token;
    }

    /// Swaps the keys of the context <paramref name="token"/> owns without touching what it covers; a no-op when that token is no longer current.
    public void Replace(int token, DockContext context)
    {
        EnforceKeyLimit(context);
        if (Current is null || token != _token)
            return;
        Current = context;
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

    /// Clears the dock only if <paramref name="token"/> is still the most recent Enter() — a stale
    /// caller superseded by a sibling's own Enter() is a silent no-op rather than a clobber (#5563).
    public void Exit(int token)
    {
        if (Current is null)
            return;
        if (_under is { } under && token == under.Token)
        {
            _under = null;
            return;
        }

        if (token != _token)
            return;
        if (_under is { } covered)
        {
            _under = null;
            _token = covered.Token;
            Current = covered.Context;
            CanSave = covered.CanSave;
            GuideOpen = false;
            Changed?.Invoke();
            return;
        }

        ForceExit();
    }

    // #6198 — a backstop for a page that hosts a FAMILY of sibling detail sheets on ONE route (the
    // feed's master-detail: EventDetail/ClientDetail/SpaceDetail/… all mount under /me/feed, no URL
    // change between them), where ExitIfForeign's path comparison is structurally blind: switching feed
    // groups, or simply closing the open sheet, never changes CurrentPath(), so a dock a sheet failed to
    // Exit() (observed live: EventDetail's «Редагувати»/«Додати запис» keys survived onto the bare
    // Клієнти list after its own sheet had closed) has no other guard to catch it. The owning page calls
    // this once it knows definitively that NONE of its sibling sheets should be open — after its own
    // ClearSelection(), not on every render — so it never fights a sheet that is still legitimately
    // open or races a sibling's Enter() for a DIFFERENT sheet opening in the same gesture (that Enter
    // always runs later, from the new sheet's own OnAfterRenderAsync, after this call already returned).
    public void ExitOwnedFamily() => ForceExit();

    private void ForceExit()
    {
        _under = null;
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
        ForceExit();
    }

    private string CurrentPath()
    {
        var relative = _nav.ToBaseRelativePath(_nav.Uri);
        var queryStart = relative.IndexOf('?');
        return queryStart < 0 ? relative : relative[..queryStart];
    }
}
