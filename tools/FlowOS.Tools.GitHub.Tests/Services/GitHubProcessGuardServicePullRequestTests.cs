using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Services;

namespace FlowOS.Tools.GitHub.Tests.Services;

public sealed class GitHubProcessGuardServicePullRequestTests
{
    private static readonly GitHubRepositoryRef Repository = new("org", "repo");

    private static GitHubPullRequestDetails BuildPr(string body, string title = "My PR") =>
        new(1, new GitHubNodeId("pr-1"), title, body, "OPEN",
            Array.Empty<GitHubLabelInfo>(), null,
            Array.Empty<GitHubRepositoryRef>(), Repository,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "author",
            Array.Empty<GitHubProjectItemInfo>(), Array.Empty<GitHubIssueRef>());

    private static string CompliantBody => """
        ## Summary

        Change description.

        ## Related Issues

        Closes #5

        ## Scope / Impact

        - [ ] Tenant boundaries reviewed

        ## Validation

        - Commands run / reason not run: dotnet test

        ## Traceability

        - Trace IDs: TRC-001
        """;

    [Fact]
    public async Task ValidatePullRequestReadinessAsync_IsClean_WhenBodyIsCompliant()
    {
        var service = new GitHubProcessGuardService();
        var result = await service.ValidatePullRequestReadinessAsync(BuildPr(CompliantBody), CancellationToken.None);

        Assert.True(result.IsClean);
        Assert.Equal(0, result.ExitCode);
    }

    [Fact]
    public async Task ValidatePullRequestReadinessAsync_ReportsViolation_WhenTitleIsEmpty()
    {
        var service = new GitHubProcessGuardService();
        var result = await service.ValidatePullRequestReadinessAsync(BuildPr(CompliantBody, title: ""), CancellationToken.None);

        Assert.Contains(result.ManualOnly, f => f.Code == "MissingPRTitle");
    }

    [Fact]
    public async Task ValidatePullRequestReadinessAsync_ReportsViolation_WhenRequiredSectionMissing()
    {
        var body = CompliantBody.Replace("## Traceability", "## Other", StringComparison.Ordinal);
        var service = new GitHubProcessGuardService();
        var result = await service.ValidatePullRequestReadinessAsync(BuildPr(body), CancellationToken.None);

        Assert.Contains(result.ManualOnly, f => f.Code == "MissingSection_Traceability");
    }

    [Fact]
    public async Task ValidatePullRequestReadinessAsync_ReportsViolation_WhenTraceIdsMissing()
    {
        var body = CompliantBody.Replace("Trace IDs: TRC-001", "No IDs here.", StringComparison.Ordinal);
        var service = new GitHubProcessGuardService();
        var result = await service.ValidatePullRequestReadinessAsync(BuildPr(body), CancellationToken.None);

        Assert.Contains(result.ManualOnly, f => f.Code == "MissingTraceIds");
    }

    [Fact]
    public async Task ValidatePullRequestReadinessAsync_ReportsViolation_WhenCommandsRunLineMissing()
    {
        var body = CompliantBody.Replace("Commands run / reason not run: dotnet test", "Tests were run.", StringComparison.Ordinal);
        var service = new GitHubProcessGuardService();
        var result = await service.ValidatePullRequestReadinessAsync(BuildPr(body), CancellationToken.None);

        Assert.Contains(result.ManualOnly, f => f.Code == "MissingCommandsRunLine");
    }

    [Fact]
    public async Task ValidatePullRequestReadinessAsync_ReportsViolation_WhenIssueLinkMissing()
    {
        var body = CompliantBody.Replace("Closes #5", "No linked issue.", StringComparison.Ordinal);
        var service = new GitHubProcessGuardService();
        var result = await service.ValidatePullRequestReadinessAsync(BuildPr(body), CancellationToken.None);

        Assert.Contains(result.ManualOnly, f => f.Code == "MissingIssueLink");
    }

    [Fact]
    public async Task ValidatePullRequestReadinessAsync_AcceptsRelatedLinkFormat()
    {
        var body = CompliantBody.Replace("Closes #5", "Related: #5", StringComparison.Ordinal);
        var service = new GitHubProcessGuardService();
        var result = await service.ValidatePullRequestReadinessAsync(BuildPr(body), CancellationToken.None);

        Assert.DoesNotContain(result.ManualOnly, f => f.Code == "MissingIssueLink");
    }
}
