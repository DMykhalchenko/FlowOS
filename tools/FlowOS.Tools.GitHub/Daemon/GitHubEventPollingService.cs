using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Notifications;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.Tools.GitHub.Daemon;

internal sealed class GitHubEventPollingService(
    DaemonOptions options,
    DaemonStateStore stateStore,
    FlowOSGitHubConfig config,
    IGitHubRestClient restClient,
    SyncIssueOperation syncIssueOperation,
    PrMergedOperation prMergedOperation,
    ICiCheckRunner ciCheckRunner,
    ILogger<GitHubEventPollingService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Event polling started. Interval: {Interval}s.", options.PollInterval.TotalSeconds);

        using var timer = new PeriodicTimer(options.PollInterval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled error in polling tick. Retrying after {Interval}s.", options.PollInterval.TotalSeconds);
            }

            await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false);
        }

        logger.LogInformation("Event polling stopped.");
    }

    private async Task TickAsync(CancellationToken ct)
    {
        var state = await stateStore.LoadAsync(ct).ConfigureAwait(false);
        var repo = new GitHubRepositoryRef(config.Repository.Owner, config.Repository.Name);
        var project = config.Project.Title;
        var cursor = state.EventCursor;

        logger.LogInformation("Poll tick. Cursor: {Cursor}.", cursor);

        var issuesResult = await restClient.ListIssueLifecycleSinceAsync(repo, cursor, ct).ConfigureAwait(false);
        var prsResult = await restClient.ListMergedPullRequestsSinceAsync(repo, cursor, ct).ConfigureAwait(false);

        if (issuesResult.IsFailure)
            logger.LogWarning("Could not list issues: {Error}", string.Join("; ", issuesResult.Errors));

        if (prsResult.IsFailure)
            logger.LogWarning("Could not list merged PRs: {Error}", string.Join("; ", prsResult.Errors));

        var issueCount = 0;
        var prCount = 0;
        var opened = new List<(int Number, string Title)>();
        var closed = new List<(int Number, string Title)>();
        var mergedPrNumbers = new List<int>();

        if (issuesResult.IsSuccess)
        {
            foreach (var issue in issuesResult.Value!)
            {
                await SyncIssueAsync(repo, issue.Number, project, ct).ConfigureAwait(false);
                issueCount++;

                if (issue.CreatedAt >= cursor)
                    opened.Add((issue.Number, issue.Title));
                else if (!issue.IsOpen && issue.ClosedAt is { } closedAt && closedAt >= cursor)
                    closed.Add((issue.Number, issue.Title));
            }
        }

        if (prsResult.IsSuccess)
        {
            foreach (var (number, _) in prsResult.Value!)
            {
                await ProcessMergedPrAsync(repo, number, ct).ConfigureAwait(false);
                mergedPrNumbers.Add(number);
                prCount++;
            }
        }

        // One consolidated desktop notification per tick (fewer-but-informative) — no-ops when the
        // display is unavailable or FLOWOS_NO_DESKTOP_NOTIFY is set.
        var activity = NotificationMessages.RepoActivity(opened, closed, mergedPrNumbers);
        if (activity is not null)
            DesktopNotifier.Send(activity);

        var checkedShas = await TryCheckPullRequestsAsync(repo, state.CheckedPrShas, ct).ConfigureAwait(false);

        var newCursor = DateTimeOffset.UtcNow;
        await stateStore.SaveAsync(state with { EventCursor = newCursor, CheckedPrShas = checkedShas }, ct).ConfigureAwait(false);

        logger.LogInformation(
            "Poll tick done. Issues synced: {IssueCount}. PRs processed: {PrCount}. Cursor advanced to {NewCursor}.",
            issueCount, prCount, newCursor);
    }

    // Opt-in self-hosted CI trigger: launch `ci test` for an open PR whose head SHA we haven't checked
    // yet (new PR or fresh push). Serialized — at most one run in flight; a deferred PR is retried next
    // tick because its SHA stays unrecorded until a launch succeeds.
    private async Task<IReadOnlyDictionary<int, string>> TryCheckPullRequestsAsync(
        GitHubRepositoryRef repo, IReadOnlyDictionary<int, string> checkedShas, CancellationToken ct)
    {
        if (!options.CheckPullRequests)
            return checkedShas;

        if (ciCheckRunner.IsRunning)
        {
            logger.LogDebug("PR check: a ci test is still running; deferring this tick.");
            return checkedShas;
        }

        var openResult = await restClient.ListOpenPullRequestsAsync(repo, ct).ConfigureAwait(false);
        if (openResult.IsFailure)
        {
            logger.LogWarning("PR check: could not list open PRs: {Error}", string.Join("; ", openResult.Errors));
            return checkedShas;
        }

        var next = openResult.Value!
            .FirstOrDefault(pr => !pr.IsDraft && checkedShas.GetValueOrDefault(pr.Number) != pr.HeadSha);
        if (next is null)
            return checkedShas;

        logger.LogInformation("PR check: launching ci test for PR #{Pr} ({Sha}).", next.Number, next.HeadSha[..Math.Min(7, next.HeadSha.Length)]);
        ciCheckRunner.Start(next.Number);

        return new Dictionary<int, string>(checkedShas) { [next.Number] = next.HeadSha };
    }

    private async Task SyncIssueAsync(GitHubRepositoryRef repo, int issueNumber, string project, CancellationToken ct)
    {
        try
        {
            var command = new SyncIssueCommand(repo, issueNumber, project);
            var result = await syncIssueOperation.ExecuteAsync(command, ct).ConfigureAwait(false);
            if (result.IsFailure)
                logger.LogWarning("Issue sync failed for #{Number}: {Error}", issueNumber, string.Join("; ", result.Errors));
            else
                logger.LogDebug("Issue #{Number} synced.", issueNumber);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Exception syncing issue #{Number}. Skipping.", issueNumber);
        }
    }

    private async Task ProcessMergedPrAsync(GitHubRepositoryRef repo, int prNumber, CancellationToken ct)
    {
        try
        {
            var command = new PrMergedCommand(repo, prNumber);
            var result = await prMergedOperation.ExecuteAsync(command, ct).ConfigureAwait(false);
            if (result.IsFailure)
                logger.LogWarning("pr merged failed for #{Number}: {Error}", prNumber, string.Join("; ", result.Errors));
            else if (result.Value!.Failed.Count > 0)
                logger.LogWarning("pr merged for #{Number} had failures: {Failures}", prNumber, string.Join("; ", result.Value.Failed));
            else
                logger.LogDebug("PR #{Number} merged processing done.", prNumber);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Exception processing merged PR #{Number}. Skipping.", prNumber);
        }
    }
}
