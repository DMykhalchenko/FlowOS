namespace FlowOS.Tools.GitHub.Deploy;

public sealed record DeployBuildOutcome(
    ImageVersion Version,
    PodmanBuildPlan Plan,
    int ExitCode,
    bool DryRun);
