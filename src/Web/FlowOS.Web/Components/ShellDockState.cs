namespace FlowOS.Web.Components;

// Contextual nav-dock (page-canon §shell, component-canon §contextual dock): while a settings/editor
// surface is open, the three nav keys (Feed·Calendar·Profile) are replaced by Close·Guide·Save.
// The page Enter()s the context on init and Exit()s on dispose; MainLayout consumes Changed to drive
// FlowDock. Scoped per circuit, like ShellGateState.
public sealed class ShellDockState
{
    public DockContext? Current { get; private set; }
    public bool ContextActive => Current is not null;
    public bool CanSave { get; private set; }
    public bool GuideOpen { get; private set; }

    public event Action? Changed;

    public void Enter(DockContext context)
    {
        Current = context;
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
        CanSave = false;
        GuideOpen = false;
        Changed?.Invoke();
    }
}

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

// A single morphed contextual-dock key (#2004). Icon is a FlowIcon name.
public sealed record DockKey(
    string Label,
    string IconName,
    Func<Task> OnClick,
    DockKeyKind Kind = DockKeyKind.Default,
    bool Enabled = true);

public enum DockKeyKind { Default, Primary, Danger }
