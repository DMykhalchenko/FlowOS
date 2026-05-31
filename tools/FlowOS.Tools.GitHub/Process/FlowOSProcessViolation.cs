namespace FlowOS.Tools.GitHub.Process;

public sealed record FlowOSProcessViolation(string Code, string Message, string? Field = null);
