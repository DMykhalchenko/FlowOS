namespace FlowOS.Tools.GitHub.Deploy;

public sealed record BackupOutcome(
    string LocalPath,
    string? R2Key,
    bool R2Configured,
    int Pruned,
    bool Executed);
