namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>Result of a compose-lifecycle command: the resolved target, the plan, and (when executed) its exit code.</summary>
public sealed record DeployComposeOutcome(DeployTarget Target, DeployComposePlan Plan, bool Executed, int ExitCode);
