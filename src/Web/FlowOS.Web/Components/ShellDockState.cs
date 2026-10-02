// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;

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

    public ShellDockState(NavigationManager nav) => _nav = nav;

    public DockContext? Current { get; private set; }
    public bool ContextActive => Current is not null;
    public bool CanSave { get; private set; }
    public bool GuideOpen { get; private set; }

    // #6831, component-canon §4d — the sheet-close layer. A sheet that is open over the page puts ONE lit
    // «Закрити» key on the dock without touching Current, so closing it hands the page its own keys back
    // untouched. A stack, not a slot: a sheet opened from a sheet (a picker inside a confirm) closes
    // back to the one beneath it. Tokens make a stale CloseSheet() a no-op, like Exit() (#5563).
    private readonly List<(int Token, int DockTokenAtOpen, Func<Task> OnClose)> _sheets = [];
    private int _sheetToken;

    public bool SheetActive => _sheets.Count > 0;

    /// True while the dock should show the sheet's «Закрити»: a sheet is up AND no surface has Enter()ed its
    /// own keys since it opened. A sheet that carries its own dock (a form step's confirm, a drill-in's
    /// «Назад») entered after it opened, so its keys win — it already holds its own exit (§4d).
    public bool SheetCloseVisible => _sheets.Count > 0 && _sheets[^1].DockTokenAtOpen == _token;

    public event Action? Changed;

    public int OpenSheet(Func<Task> onClose)
    {
        var token = ++_sheetToken;
        _sheets.Add((token, _token, onClose));
        Changed?.Invoke();
        return token;
    }

    public void CloseSheet(int token)
    {
        if (_sheets.RemoveAll(s => s.Token == token) == 0)
            return;
        Changed?.Invoke();
    }

    /// The dock's «Закрити» key: closes the topmost sheet.
    public Task CloseTopSheetAsync() => _sheets.Count == 0 ? Task.CompletedTask : _sheets[^1].OnClose();

    /// Returns a token — hand it back to <see cref="Exit"/> (typically from <c>Dispose</c>) so a stale
    /// exit from a sibling that has since been superseded cannot clear a newer Enter().
    public int Enter(DockContext context)
    {
        var token = ++_token;
        Current = context;
        _originPath = CurrentPath();
        CanSave = false;
        GuideOpen = false;
        Changed?.Invoke();
        return token;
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
        if (Current is null || token != _token)
            return;
        ForceExit();
    }

    // #6198 — a backstop for a page that hosts a FAMILY of sibling detail sheets on ONE route (the
    // feed's master-detail: EventDetail/ClientDetail/SpaceDetail/… all mount under /me/feed, no URL
    // change between them), where ExitIfForeign's path comparison is structurally blind: switching feed
    // groups, or simply closing the open sheet, never changes CurrentPath(), so a dock a sheet failed to
    // Exit() (observed live: EventDetail's «Редагувати»/«Додати учасника» keys survived onto the bare
    // Клієнти list after its own sheet had closed) has no other guard to catch it. The owning page calls
    // this once it knows definitively that NONE of its sibling sheets should be open — after its own
    // ClearSelection(), not on every render — so it never fights a sheet that is still legitimately
    // open or races a sibling's Enter() for a DIFFERENT sheet opening in the same gesture (that Enter
    // always runs later, from the new sheet's own OnAfterRenderAsync, after this call already returned).
    public void ExitOwnedFamily() => ForceExit();

    private void ForceExit()
    {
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
