namespace FlowOS.Tools.GitHub.Quality.Models;

public enum QualityGateState
{
    Passed,
    Warning,
    Failed,
    ManualVerificationRequired,
    SkippedWithJustification,
}
