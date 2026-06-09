namespace FlowOS.Tools.GitHub.Deploy;

public sealed record DeployRunOutcome(
    DeployTarget Target,
    ImageVersion Version,
    string ImageTag,
    DeployRunPlan Plan,
    ReleaseRecord Record,
    bool Executed,
    int ExitCode);
