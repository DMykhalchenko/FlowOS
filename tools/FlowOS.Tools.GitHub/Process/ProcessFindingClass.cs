namespace FlowOS.Tools.GitHub.Process;

public enum ProcessFindingClass
{
    /// <summary>Deterministic, non-destructive, reversible — applied automatically.</summary>
    SafeToApply,

    /// <summary>Safe but consequential — applied only with explicit --confirm.</summary>
    RequiresConfirm,

    /// <summary>Requires human authorship or judgment — never auto-applied.</summary>
    ManualOnly,
}
