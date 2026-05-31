using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Process;

public sealed record FlowOSIssueReadinessReport(GitHubIssueDetails Issue, FlowOSProcessResult ProcessResult);
