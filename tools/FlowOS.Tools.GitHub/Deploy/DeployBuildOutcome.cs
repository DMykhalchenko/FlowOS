namespace FlowOS.Tools.GitHub.Deploy;

public sealed record DeployBuildOutcome(
    ImageVersion Version,
    PodmanBuildPlan Plan,
    PodmanPushPlan Push,
    int ExitCode,
    bool DryRun,
    bool Pushed);
