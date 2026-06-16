using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Audit;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Process;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class IssueCreateCommand
{
    private const string DefaultAuditPath = ".flowos-tooling/audit.json";

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repo))
        {
            Console.Error.WriteLine("Missing --owner or --repo parameter (and no config default).");
            return 1;
        }

        var title = CommandHelper.GetOption(args, "--title");
        var labels = CommandHelper.GetAll(args, "--label");
        var milestone = CommandHelper.GetOption(args, "--milestone");
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");
        var confirm = CommandHelper.HasFlag(args, "--confirm");
        var hasParent = CommandHelper.TryGetInt(args, "--parent", out var parentIssue);
        var relatedIssue = CommandHelper.GetOption(args, "--related-issue");

        if (!TryResolveBody(args, out var body))
            return 1;

        if (relatedIssue is not null)
            body = InjectRelatedIssueSection(body, relatedIssue);

        var validationErrors = IssueCreateValidator.Validate(title, labels, milestone);
        if (validationErrors.Count > 0)
        {
            Console.Error.WriteLine("Issue create blocked — required metadata missing:");
            foreach (var error in validationErrors)
                Console.Error.WriteLine("  - " + error);
            return 1;
        }

        var relatedDocsCount = 0;
        if (!CommandHelper.HasFlag(args, "--no-related-docs"))
        {
            var readmePath = CommandHelper.Resolve(args, "--docs-readme", null, "docs/README.md")!;
            var related = RelatedDocsFinder.Find(labels, title!, DocsCatalogReader.Read(readmePath));
            var section = RelatedDocsFinder.RenderSection(related);
            if (section is not null)
            {
                relatedDocsCount = related.Count;
                body = body.Length == 0 ? section + "\n" : body.TrimEnd() + "\n\n" + section + "\n";
            }
        }

        if (dryRun)
        {
            Console.WriteLine($"Dry run: would create issue '{title}'");
            Console.WriteLine($"  labels:       {string.Join(", ", labels)}");
            Console.WriteLine($"  milestone:    {milestone}");
            Console.WriteLine($"  related docs: {relatedDocsCount}");
            if (hasParent)
                Console.WriteLine($"  parent:       #{parentIssue} (would call relation ensure after creation)");
            Console.WriteLine("--- composed body ---");
            Console.WriteLine(body);
            Console.WriteLine("--- end body ---");
            return 0;
        }

        if (!confirm)
        {
            Console.Error.WriteLine("Refusing to create an issue without --confirm. Re-run with --confirm, or use --dry-run to preview.");
            return 1;
        }

        var operation = provider.GetRequiredService<CreateIssueOperation>();
        var command = new CreateIssueCommand(new GitHubRepositoryRef(owner, repo), title!, body, labels, milestone, Confirm: true);
        var result = await operation.ExecuteAsync(command, CancellationToken.None).ConfigureAwait(false);
        if (result.IsFailure)
        {
            Console.Error.WriteLine("Issue create failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var report = result.Value!;
        var auditPath = CommandHelper.Resolve(args, "--audit-out", null, DefaultAuditPath)!;
        await new AuditLogger(auditPath).LogAppliedAsync(
            "issue create",
            $"#{report.IssueNumber}",
            new[] { new ProcessFinding("issue.created", $"Created issue '{title}'", ProcessFindingClass.RequiresConfirm) },
            CancellationToken.None).ConfigureAwait(false);

        Console.WriteLine($"Issue #{report.IssueNumber} created: {report.Url}");

        if (hasParent)
        {
            var relOp = new EnsureParentRelationOperation(provider.GetRequiredService<IGitHubRelationService>());
            var relCmd = new EnsureParentRelationCommand(
                new GitHubRepositoryRef(owner, repo),
                parentIssue,
                report.IssueNumber,
                GitHubRelationMode.NativePreferred,
                DryRun: false);
            var relResult = await relOp.ExecuteAsync(relCmd, CancellationToken.None).ConfigureAwait(false);
            if (relResult.IsFailure)
                Console.Error.WriteLine($"Warning: parent relation ensure failed: {string.Join("; ", relResult.Errors)}");
            else
                Console.WriteLine(relResult.Value!.PatchDescription ?? $"Parent relation #{parentIssue} already present.");
        }

        return 0;
    }

    private static string InjectRelatedIssueSection(string body, string relatedIssue)
    {
        var section = $"## Related Issues\n\nRelated: {relatedIssue}";
        return body.Length == 0 ? section + "\n" : section + "\n\n" + body;
    }

    private static bool TryResolveBody(string[] args, out string body)
    {
        body = string.Empty;
        var bodyFile = CommandHelper.GetOption(args, "--body-file");
        if (bodyFile is not null)
        {
            if (!File.Exists(bodyFile))
            {
                Console.Error.WriteLine($"--body-file not found: {bodyFile}");
                return false;
            }
            body = File.ReadAllText(bodyFile);
            return true;
        }

        body = CommandHelper.GetOption(args, "--body") ?? string.Empty;
        return true;
    }
}
