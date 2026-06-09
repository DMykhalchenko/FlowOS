using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Branch;

public sealed record BranchCleanupParams(
    GitHubRepositoryRef Repository,
    int? OlderThanDays,
    bool Confirm,
    bool DryRun);

public sealed record BranchCleanupResult(
    IReadOnlyList<MergedBranchInfo> Found,
    IReadOnlyList<string> Deleted,
    IReadOnlyList<string> Failed);

public sealed class BranchCleanupOperation(IGitHubRestClient restClient)
{
    public async Task<Result<BranchCleanupResult>> ExecuteAsync(BranchCleanupParams command, CancellationToken cancellationToken)
    {
        var listResult = await restClient.ListMergedBranchesAsync(
            command.Repository, command.OlderThanDays, cancellationToken).ConfigureAwait(false);

        if (listResult.IsFailure)
            return Result<BranchCleanupResult>.Failure(listResult.Errors);

        var branches = listResult.Value!;

        PrintFoundTable(branches, command);

        if (branches.Count == 0)
            return Result<BranchCleanupResult>.Success(new BranchCleanupResult(branches, [], []));

        if (command.DryRun || !command.Confirm)
            return Result<BranchCleanupResult>.Success(new BranchCleanupResult(branches, [], []));

        var deleted = new List<string>();
        var failed = new List<string>();

        foreach (var branch in branches)
        {
            var del = await restClient.DeleteBranchAsync(command.Repository, branch.BranchName, cancellationToken).ConfigureAwait(false);
            if (del.IsSuccess)
            {
                deleted.Add(branch.BranchName);
                Console.WriteLine($"  Deleted: {branch.BranchName}");
            }
            else
            {
                failed.Add(branch.BranchName);
                Console.Error.WriteLine($"  Failed:  {branch.BranchName} — {string.Join("; ", del.Errors)}");
            }
        }

        Console.WriteLine();
        Console.WriteLine($"Done. Deleted {deleted.Count}/{branches.Count} branches.");

        return Result<BranchCleanupResult>.Success(new BranchCleanupResult(branches, deleted, failed));
    }

    private static void PrintFoundTable(IReadOnlyList<MergedBranchInfo> branches, BranchCleanupParams command)
    {
        var qualifier = command.OlderThanDays.HasValue
            ? $" merged more than {command.OlderThanDays} day(s) ago"
            : string.Empty;

        if (branches.Count == 0)
        {
            Console.WriteLine($"No stale merged branches found{qualifier}.");
            return;
        }

        var action = command.DryRun ? "[DRY RUN] Would delete" : command.Confirm ? "Will delete" : "Found (pass --confirm to delete)";
        Console.WriteLine($"{action} {branches.Count} merged branch(es){qualifier}:");
        Console.WriteLine();
        Console.WriteLine($"  {"Branch",-55} {"PR",5}  {"Merged"}");
        Console.WriteLine($"  {new string('-', 55)} {new string('-', 5)}  {new string('-', 20)}");

        foreach (var b in branches.OrderByDescending(x => x.MergedAt))
        {
            var age = DateTimeOffset.UtcNow - b.MergedAt;
            var ageStr = age.TotalDays >= 1 ? $"{(int)age.TotalDays}d ago" : $"{(int)age.TotalHours}h ago";
            Console.WriteLine($"  {b.BranchName,-55} #{b.PrNumber,4}  {ageStr}");
        }

        Console.WriteLine();
    }
}
