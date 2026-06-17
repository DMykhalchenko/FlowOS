using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Auth;
using FlowOS.Tools.GitHub.Branch;
using FlowOS.Tools.GitHub.Ci;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.Milestone;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Rest;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.LocalRules;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Tools.GitHub.Cli;
using FlowOS.Tools.GitHub.Cli.Commands;

var config = FlowOSGitHubConfigLoader.Load(args);
var normalizedArgs = FlowOSGitHubProgram.NormalizeArgs(args);

if (FlowOSGitHubProgram.IsHelpRequest(normalizedArgs))
{
    FlowOSGitHubProgram.PrintHelp();
    return 0;
}

// Offline (local-only) commands run on the build/deploy host and need no GitHub token or
// services — they orchestrate git + podman locally. Dispatch them before the token gate.
if (normalizedArgs.Length > 0
    && (normalizedArgs[0].Equals("deploy", StringComparison.OrdinalIgnoreCase)
        || normalizedArgs[0].Equals("tools", StringComparison.OrdinalIgnoreCase)
        || normalizedArgs[0].Equals("menu", StringComparison.OrdinalIgnoreCase)
        || normalizedArgs[0].Equals("badge", StringComparison.OrdinalIgnoreCase)))
{
    return OfflineCommandDispatcher.Execute(normalizedArgs);
}

// Repo token: GITHUB_TOKEN first — always has repository access in CI.
var repoToken = FlowOSGitHubProgram.ResolveRepoToken(normalizedArgs);
if (string.IsNullOrWhiteSpace(repoToken))
{
    Console.Error.WriteLine("GitHub token is required. Provide --token or set one of: GITHUB_TOKEN, GH_TOKEN, FLOWOS_GITHUB_TOKEN, GITHUB_PAT.");
    return 1;
}

// Project token: FLOWOS_GITHUB_TOKEN first — needs project scope for Projects v2 mutations.
// Falls back to repoToken when no project-scoped PAT is configured.
var projectToken = FlowOSGitHubProgram.ResolveProjectToken(normalizedArgs) ?? repoToken;

var services = new ServiceCollection();
services.AddSingleton(config);
services.AddSingleton<IGitHubGraphQlClient>(_ => new GitHubGraphQlClient(new HttpClient(), repoToken));
services.AddSingleton<IGitHubRestClient>(_ => new GitHubRestClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, repoToken));
services.AddSingleton<IGitHubProcessGuardService, GitHubProcessGuardService>();
services.AddSingleton<IGitHubNodeIdResolver, GitHubNodeIdResolver>();
services.AddSingleton<IGitHubIssueService, GitHubIssueService>();
// Project service uses projectToken — needs project scope for ProjectV2 queries and mutations.
services.AddSingleton<IGitHubProjectService>(sp =>
    new GitHubProjectService(
        new GitHubGraphQlClient(new HttpClient(), projectToken),
        sp.GetRequiredService<IGitHubNodeIdResolver>()));
services.AddSingleton<IGitHubLabelService, GitHubLabelService>();
services.AddSingleton<IGitHubMilestoneService, GitHubMilestoneService>();
services.AddSingleton<IGitHubRelationService, GitHubRelationService>();
services.AddSingleton<IGitHubPullRequestService, GitHubPullRequestService>();
services.AddSingleton<IFlowOSBacklogMapReader, FlowOSBacklogMapReader>();
services.AddSingleton<IFlowOSLabelTaxonomyReader, FlowOSLabelTaxonomyReader>();
services.AddSingleton<IFlowOSMilestoneRoadmapReader, FlowOSMilestoneRoadmapReader>();
services.AddSingleton<IFlowOSProjectFieldMapReader, FlowOSProjectFieldMapReader>();
services.AddSingleton<IFlowOSLocalRulesReader, FlowOSLocalRulesReader>();
services.AddSingleton<ExportGitHubStateOperation>();
services.AddSingleton<DetectBacklogDriftOperation>();
services.AddSingleton<PlanDriftApplyOperation>();
services.AddSingleton<RepairRelationPlanOperation>();
services.AddSingleton<ApplyRelationRepairOperation>();
services.AddSingleton<BacklogNormalizeOperation>();
services.AddSingleton<AuthCapabilityCheckOperation>();
services.AddSingleton<MilestoneNormalizeOperation>();
// Project field operations use projectToken for ProjectV2 queries/mutations.
services.AddSingleton<DetectProjectFieldDriftOperation>(sp =>
    new DetectProjectFieldDriftOperation(
        sp.GetRequiredService<IGitHubProjectService>(),
        new GitHubGraphQlClient(new HttpClient(), repoToken),
        new GitHubGraphQlClient(new HttpClient(), projectToken),
        sp.GetRequiredService<IFlowOSProjectFieldMapReader>()));
services.AddSingleton<PlanProjectFieldDriftOperation>();
services.AddSingleton<ApplyProjectFieldDriftOperation>(_ =>
    new ApplyProjectFieldDriftOperation(new GitHubGraphQlClient(new HttpClient(), projectToken)));
services.AddSingleton<ProcessAuditOperation>();
services.AddSingleton<ProcessReEvaluateOperation>();
services.AddSingleton<SyncIssueOperation>();
services.AddSingleton<BulkSyncOperation>();
services.AddSingleton<ValidatePullRequestBodyOperation>();
services.AddSingleton<OpenPullRequestOperation>();
services.AddSingleton<CreateIssueOperation>();
services.AddSingleton<CollectIssueWorkContextOperation>();
services.AddSingleton<EvaluateIterationCandidatesOperation>();
services.AddSingleton<GenerateIterationPlanOperation>();
services.AddSingleton<AssignIterationOperation>(_ => new AssignIterationOperation(
    new GitHubGraphQlClient(new HttpClient(), projectToken)));
services.AddSingleton<CalculateCapacityOperation>();
services.AddSingleton<ForecastDeliveryCapacityOperation>();
services.AddSingleton<EvaluateReleaseQualityOperation>();
services.AddSingleton<EvaluateReleaseReadinessOperation>();
services.AddSingleton<GenerateProjectHealthReportOperation>();
services.AddSingleton<AuditTraceabilityOperation>();
services.AddSingleton<PrMergedOperation>();
services.AddSingleton<CiRouteOperation>();
services.AddSingleton<CiTestOperation>();
services.AddSingleton<BranchCleanupOperation>();

var provider = services.BuildServiceProvider();
return await CommandDispatcher.ExecuteAsync(normalizedArgs, provider);

static class OfflineCommandDispatcher
{
    public static int Execute(string[] args)
    {
        if (args.Length > 0 && args[0].Equals("menu", StringComparison.OrdinalIgnoreCase))
            return MenuCommand.Execute(args);

        var command = string.Join(' ', args.Take(2)).ToLowerInvariant();
        return command switch
        {
            "deploy version"   => DeployVersionCommand.Execute(args),
            "deploy build"     => DeployBuildCommand.Execute(args),
            "deploy run"       => DeployRunCommand.Execute(args),
            "deploy down"      => DeployDownCommand.Execute(args),
            "deploy reset"     => DeployResetCommand.Execute(args),
            "deploy backup"    => DeployBackupCommand.Execute(args),
            "deploy secrets"   => DeploySecretsCommand.Execute(args),
            "tools image"      => ToolsImageCommand.Execute(args),
            "badge coverage"   => BadgeCoverageCommand.Execute(args),
            "badge milestone"  => BadgeMilestoneCommand.Execute(args),
            _ => Unknown(),
        };

        static int Unknown()
        {
            Console.Error.WriteLine("Unknown offline command. Try: deploy version | deploy build [--dry-run] | deploy run --env <local|demo|staging|production> [--dry-run] | deploy down --env <env> [--dry-run] | deploy reset --env <local|demo> [--dry-run] | deploy backup --env <staging|production> [--keep N] | tools image [--no-push] [--dry-run]");
            return 1;
        }
    }
}

static class CommandDispatcher
{
    public static async Task<int> ExecuteAsync(string[] args, IServiceProvider provider)
    {
        if (args.Length == 0)
        {
            PrintHelp();
            return 1;
        }

        // Commands are two words (e.g. "label sync", "drift detect").
        // Commands are one or two words. Take two, but also check the first word alone
        // so single-word commands like "daemon" work regardless of following flags.
        var command = string.Join(' ', args.Take(2)).ToLowerInvariant();
        if (command.StartsWith("daemon", StringComparison.Ordinal)) command = "daemon";
        switch (command)
        {
            case "auth check":
                return await AuthCheckCommand.ExecuteAsync(provider, args);
            case "issue create":
                return await IssueCreateCommand.ExecuteAsync(provider, args);
            case "issue read":
                return await IssueReadCommand.ExecuteAsync(provider, args);
            case "issue list":
                return await IssueListCommand.ExecuteAsync(provider, args);
            case "issue audit":
                return await IssueAuditCommand.ExecuteAsync(provider, args);
            case "issue normalize":
                return await IssueNormalizeCommand.ExecuteAsync(provider, args);
            case "issue export":
                return await IssueExportCommand.ExecuteAsync(provider, args);
            case "relation ensure":
                return await RelationEnsureCommand.ExecuteAsync(provider, args);
            case "relation audit":
                return await RelationAuditCommand.ExecuteAsync(provider, args);
            case "label sync":
                return await LabelSyncCommand.ExecuteAsync(provider, args);
            case "project sync":
                return await ProjectSyncCommand.ExecuteAsync(provider, args);
            case "pr evidence":
                return await PullRequestEvidenceCommand.ExecuteAsync(provider, args);
            case "pr validate":
                return await PullRequestValidateCommand.ExecuteAsync(provider, args);
            case "pr open":
                return await PullRequestOpenCommand.ExecuteAsync(provider, args);
            case "pr merged":
                return await PullRequestMergedCommand.ExecuteAsync(provider, args);
            case "issue sync":
                return await IssueSyncCommand.ExecuteAsync(provider, args);
            case "backlog sync":
                return await BacklogSyncCommand.ExecuteAsync(provider, args);
            case "dev start":
                return await DevStartCommand.ExecuteAsync(provider, args);
            case "work start":
                return await WorkStartCommand.ExecuteAsync(provider, args);
            case "work finish":
                return await WorkFinishCommand.ExecuteAsync(provider, args);
            case "state export":
                return await StateExportCommand.ExecuteAsync(provider, args);
            case "drift detect":
                return await DriftDetectCommand.ExecuteAsync(provider, args);
            case "drift plan":
                return await DriftPlanCommand.ExecuteAsync(provider, args);
            case "relation repair":
                return await RelationRepairCommand.ExecuteAsync(provider, args);
            case "relation apply":
                return await RelationApplyCommand.ExecuteAsync(provider, args);
            case "backlog normalize":
                return await BacklogNormalizeCommand.ExecuteAsync(provider, args);
            case "milestone normalize":
                return await MilestoneNormalizeCommand.ExecuteAsync(provider, args);
            case "process audit":
                return await ProcessAuditCommand.ExecuteAsync(provider, args);
            case "process re-evaluate":
                return await ProcessReEvaluateCommand.ExecuteAsync(provider, args);
            case "project fields":
                return await ProjectFieldsCommand.ExecuteAsync(provider, args);
            case "iteration candidates":
                return await IterationCandidatesCommand.ExecuteAsync(provider, args);
            case "iteration plan":
                return await IterationPlanCommand.ExecuteAsync(provider, args);
            case "iteration assign":
                return await IterationAssignCommand.ExecuteAsync(provider, args);
            case "iteration create":
                return await IterationCreateCommand.ExecuteAsync(provider, args);
            case "iteration next":
                return await IterationNextCommand.ExecuteAsync(provider, args);
            case "capacity calculate":
                return await CapacityCalculateCommand.ExecuteAsync(provider, args);
            case "capacity forecast":
                return await CapacityForecastCommand.ExecuteAsync(provider, args);
            case "quality evaluate":
                return await QualityEvaluateCommand.ExecuteAsync(provider, args);
            case "release evaluate":
                return await ReleaseEvaluateCommand.ExecuteAsync(provider, args);
            case "health report":
                return await HealthReportCommand.ExecuteAsync(provider, args);
            case "trace audit":
                return await TraceAuditCommand.ExecuteAsync(provider, args);
            case "ci route":
                return await CiRouteCommand.ExecuteAsync(provider, args);
            case "ci test":
                return await CiTestCommand.ExecuteAsync(provider, args);
            case "ci status":
                return await CiStatusCommand.ExecuteAsync(args);
            case "branch cleanup":
                return await BranchCleanupCommand.ExecuteAsync(provider, args);
            case "daemon":
                return await DaemonCommand.ExecuteAsync(provider, args);
            default:
                PrintHelp();
                return 1;
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("Usage: flowos-github <command> [options]");
        Console.WriteLine("  Config defaults are loaded from scripts/github/flowos-github.config.json (or --config <path>).");
        Console.WriteLine("  Explicit args always override config defaults.");
        Console.WriteLine();
        Console.WriteLine("Commands:");
        Console.WriteLine("  flowos-github auth check [--capabilities] [--owner <o>] [--repo <r>] [--project <title>] [--out <dir>]");
        Console.WriteLine("  flowos-github issue create --title <t> [--body <b>|--body-file <path>] --label <type:*> --label <priority:P*> --label <domain:*> --milestone <m> [--parent <N>] [--related-issue <ref>] [--owner <o>] [--repo <r>] [--no-related-docs] (--confirm | --dry-run)");
        Console.WriteLine("  flowos-github issue read --issue <number> [--owner <o>] [--repo <r>]");
        Console.WriteLine("  flowos-github issue list [--label <l>]... [--milestone <m>] [--state open|closed|all] [--limit <N>] [--json] [--owner <o>] [--repo <r>]");
        Console.WriteLine("  flowos-github issue export --owner <owner> --repo <repo> --issue <number> --out <path>");
        Console.WriteLine("  flowos-github issue audit --owner <owner> --repo <repo> --issue <number>");
        Console.WriteLine("  flowos-github issue normalize --owner <owner> --repo <repo> --issue <number> [--dry-run]");
        Console.WriteLine("  flowos-github relation ensure --owner <owner> --repo <repo> --parent <number> --child <number> [--relation-mode NativePreferred|NativeOnly|BodyMirrorOnly] [--dry-run]");
        Console.WriteLine("  flowos-github relation audit --owner <owner> --repo <repo> --map <path> --out <path>");
        Console.WriteLine("  flowos-github label sync --owner <owner> --repo <repo> --taxonomy <path> [--dry-run]");
        Console.WriteLine("  flowos-github project sync --owner <owner> --repo <repo> --project <title> [--dry-run]");
        Console.WriteLine("  flowos-github pr evidence --owner <owner> --repo <repo> --pr <number> --out <path>");
        Console.WriteLine("  flowos-github pr validate --owner <owner> --repo <repo> --pr <number> [--template <path>] [--out <path>]");
        Console.WriteLine("  flowos-github pr open --owner <owner> --repo <repo> --issue <number> [--branch <b>] [--base <b>] [--template <path>]");
        Console.WriteLine("  flowos-github pr merged --owner <owner> --repo <repo> --pr <number>");
        Console.WriteLine("  flowos-github issue sync --owner <owner> --repo <repo> --issue <number> [--project <title>] [--audit-out <path>]");
        Console.WriteLine("  flowos-github backlog sync [--owner <o>] [--repo <r>] [--project <title>] [--dry-run] [--include-closed]");
        Console.WriteLine("  flowos-github dev start --owner <owner> --repo <repo> --issue <number> [--base <branch>]");
        Console.WriteLine("  flowos-github work start --owner <owner> --repo <repo> --issue <number> [--base <branch>] [--context-out <path>]");
        Console.WriteLine("  flowos-github work finish --owner <owner> --repo <repo> --issue <number> [--base <branch>] [--template <path>]");
        Console.WriteLine("  flowos-github state export [--owner <owner>] [--repo <repo>] [--out <path>] [--project <title>]");
        Console.WriteLine("  flowos-github drift detect [--owner <owner>] [--repo <repo>] [--backlog-map <path>] [--project <title>] [--out <path>] [--json-out <path>]");
        Console.WriteLine("  flowos-github drift plan [--drift <json-path>] [--out <path>]");
        Console.WriteLine("  flowos-github relation repair [--owner <o>] [--repo <r>] [--backlog-map <path>] [--out <json>] [--apply --confirm]");
        Console.WriteLine("  flowos-github relation apply  [--owner <o>] [--repo <r>] [--plan <json>] [--confirm]");
        Console.WriteLine("  flowos-github backlog normalize [--owner <o>] [--repo <r>] [--out <dir>] [--report-only|--strict]");
        Console.WriteLine("  flowos-github milestone normalize [--owner <o>] [--repo <r>] [--roadmap <path>] [--out <dir>] [--apply --confirm]");
        Console.WriteLine("  flowos-github process audit [--owner <o>] [--repo <r>] [--project <title>] [--field-map <path>] [--backlog-map <path>] [--out <dir>]");
        Console.WriteLine("  flowos-github process re-evaluate [--owner <o>] [--repo <r>] [--apply --confirm]");
        Console.WriteLine("  flowos-github project fields detect [--owner <o>] [--repo <r>] [--project <title>] [--field-map <path>] [--out <json>] [--out-md <md>]");
        Console.WriteLine("  flowos-github project fields plan [--drift <json>] [--out <md>]");
        Console.WriteLine("  flowos-github iteration candidates --snapshot <path> [--out <path>]");
        Console.WriteLine("  flowos-github iteration plan --snapshot <path> --capacity <N> [--out <path>]");
        Console.WriteLine("  flowos-github iteration assign --snapshot <path> --capacity <N> --milestone <name> [--project-id <id>] [--field-id <id>] [--out <path>] [--confirm]");
        Console.WriteLine("  flowos-github iteration create --snapshot <path> --capacity <N> --milestone <name> [--start <date>] [--end <date>] [--project-id <id>] [--field-id <id>] [--dry-run | --confirm]");
        Console.WriteLine("  flowos-github iteration next [--milestone <name>] [--snapshot <path>] [--json]");
        Console.WriteLine("  flowos-github capacity calculate --snapshot <path> [--out <path>]");
        Console.WriteLine("  flowos-github capacity forecast --snapshot <path> --iterations <N> [--out <path>]");
        Console.WriteLine("  flowos-github quality evaluate [--drift <path>] [--release-readiness <path>] [--pr-evidence <path>] [--out <path>]");
        Console.WriteLine("  flowos-github release evaluate --snapshot <path> --milestone <name> [--drift <path>] [--out <path>]");
        Console.WriteLine("  flowos-github health report --snapshot <path> [--out <md>] [--json-out <json>]");
        Console.WriteLine("  flowos-github trace audit --snapshot <path> [--out <md>] [--json-out <json>]");
        Console.WriteLine("  flowos-github ci route [--diff-base <ref>] [--label <l>]... [--out <path>] [--format text|json]");
        Console.WriteLine("  flowos-github ci test --pr <N> [--owner <o>] [--repo <r>] [--source <dir>] [--coverage] [--coverage-xml <path>] [--comment] [--dry-run]");
        Console.WriteLine("  flowos-github deploy version [--format text|json]   (local; no token)");
        Console.WriteLine("  flowos-github deploy build [--image <name>] [--containerfile <path>] [--context <dir>] [--dry-run]   (local; no token)");
        Console.WriteLine("  flowos-github deploy run --env <local|demo|staging|production> [--dry-run] [--skip-backup]   (local; no token)");
        Console.WriteLine("  flowos-github deploy down --env <local|demo|staging|production> [--dry-run]   (local; podman compose down)");
        Console.WriteLine("  flowos-github deploy reset --env <local|demo> [--dry-run]   (local; down -v + rebuild + reseed)");
        Console.WriteLine("  flowos-github deploy backup --env <staging|production> [--keep <N>] [--dry-run]   (local; pg_dump -> R2)");
        Console.WriteLine("  flowos-github badge coverage --xml-path <path>   (local; Coverlet cobertura XML → Shields.io endpoint badge JSON)");
        Console.WriteLine("  flowos-github badge milestone [--state-path <path>]   (local; reads github-state.json → Shields.io milestone progress badge JSON)");
        Console.WriteLine("  flowos-github menu   (interactive; guided front-end over the commands)");
        Console.WriteLine("  flowos-github daemon [--poll-interval <seconds>] [--check-prs]   (--check-prs: auto-run ci test on PR open/push)");
    }
}
