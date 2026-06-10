namespace FlowOS.Tools.GitHub.Daemon;

/// <summary>
/// Launches a containerized `ci test` run for a PR. Behind an interface so the daemon can be tested
/// without spawning Podman, and so launches can be serialized (<see cref="IsRunning"/>).
/// </summary>
internal interface ICiCheckRunner
{
    /// <summary>True while a launched check is still running — the daemon launches one at a time.</summary>
    bool IsRunning { get; }

    /// <summary>Launch a detached `ci test` for the PR. No-op semantics if a process can't start.</summary>
    void Start(int prNumber);
}
