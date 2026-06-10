namespace FlowOS.Tools.GitHub.Daemon;

internal sealed record DaemonOptions(TimeSpan PollInterval, bool CheckPullRequests = false);
