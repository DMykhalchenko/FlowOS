namespace FlowOS.Web.Components;

// A single morphed contextual-dock key (#2004). Icon is a FlowIcon name.
public sealed record DockKey(
    string Label,
    string IconName,
    Func<Task> OnClick,
    DockKeyKind Kind = DockKeyKind.Default,
    bool Enabled = true);
