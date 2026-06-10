using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Auth;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.Milestone;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Rest;
using FlowOS.Tools.GitHub.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Daemon;

internal static class DaemonServiceConfiguration
{
    internal static void Register(
        IServiceCollection services,
        FlowOSGitHubConfig config,
        string repoToken,
        string projectToken)
    {
        services.AddSingleton(config);
        services.AddSingleton<IGitHubGraphQlClient>(_ => new GitHubGraphQlClient(new HttpClient(), repoToken));
        services.AddSingleton<IGitHubRestClient>(_ => new GitHubRestClient(new HttpClient(), repoToken));
        services.AddSingleton<IGitHubProcessGuardService, GitHubProcessGuardService>();
        services.AddSingleton<IGitHubNodeIdResolver, GitHubNodeIdResolver>();
        services.AddSingleton<IGitHubIssueService, GitHubIssueService>();
        services.AddSingleton<IGitHubProjectService>(sp =>
            new GitHubProjectService(
                new GitHubGraphQlClient(new HttpClient(), projectToken),
                sp.GetRequiredService<IGitHubNodeIdResolver>()));
        services.AddSingleton<IGitHubLabelService, GitHubLabelService>();
        services.AddSingleton<IGitHubMilestoneService, GitHubMilestoneService>();
        services.AddSingleton<IGitHubRelationService, GitHubRelationService>();
        services.AddSingleton<IGitHubPullRequestService, GitHubPullRequestService>();
        services.AddSingleton<ICiCheckRunner, ContainerCiCheckRunner>();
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
        services.AddSingleton<AssignIterationOperation>(_ =>
            new AssignIterationOperation(new GitHubGraphQlClient(new HttpClient(), projectToken)));
        services.AddSingleton<CalculateCapacityOperation>();
        services.AddSingleton<ForecastDeliveryCapacityOperation>();
        services.AddSingleton<EvaluateReleaseQualityOperation>();
        services.AddSingleton<EvaluateReleaseReadinessOperation>();
        services.AddSingleton<GenerateProjectHealthReportOperation>();
        services.AddSingleton<AuditTraceabilityOperation>();
        services.AddSingleton<PrMergedOperation>();
        services.AddSingleton(DaemonStateStore.Default());
    }
}
