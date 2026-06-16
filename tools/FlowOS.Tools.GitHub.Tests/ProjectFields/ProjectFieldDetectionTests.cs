using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.ProjectFields;
using FlowOS.Tools.GitHub.ProjectFields.Models;
using FlowOS.Tools.GitHub.Tests.Fakes;
using FlowOS.Tools.GitHub.Models;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.ProjectFields;

public sealed class ProjectFieldDetectionTests
{
    // ---- IssueFieldValueInferrer ----

    [Fact]
    public void Infer_MapsPriorityLabel_ToPriorityField()
    {
        var result = IssueFieldValueInferrer.Infer(["priority:P1", "type:task"], null, null);

        Assert.True(result.TryGetValue("Priority", out var value));
        Assert.Equal("P1", value);
    }

    [Fact]
    public void Infer_MapsTypeLabel_ToWorkTypeField()
    {
        var result = IssueFieldValueInferrer.Infer(["type:feature", "priority:P2"], null, null);

        Assert.True(result.TryGetValue("Work Type", out var value));
        Assert.Equal("Feature", value);
    }

    [Fact]
    public void Infer_MapsDomainLabel_ToDomainField()
    {
        var result = IssueFieldValueInferrer.Infer(["domain:platform"], null, null);

        Assert.True(result.TryGetValue("Domain", out var value));
        Assert.Equal("Platform", value);
    }

    [Fact]
    public void Infer_MapsDomainCrm_FirstLetterCapitalised()
    {
        var result = IssueFieldValueInferrer.Infer(["domain:crm"], null, null);

        // Inferrer applies first-letter capitalisation; detection uses OrdinalIgnoreCase comparison.
        Assert.True(result.TryGetValue("Domain", out var value));
        Assert.Equal("Crm", value);
    }

    [Fact]
    public void Infer_MapsMilestone_ToTargetMilestoneField()
    {
        var result = IssueFieldValueInferrer.Infer([], "M0 - Foundation", null);

        Assert.True(result.TryGetValue("Target Milestone", out var value));
        Assert.Equal("M0 - Foundation", value);
    }

    [Fact]
    public void ExtractTraceIds_ReturnsValue_WhenPresentInBody()
    {
        var body = "## Traceability\n\nTrace IDs: TRC-001, TRC-002\n";

        var value = IssueFieldValueInferrer.ExtractTraceIds(body);

        Assert.Equal("TRC-001, TRC-002", value);
    }

    [Theory]
    [InlineData("## Trace IDs\nTRC-001, TRC-002\n", "TRC-001, TRC-002")]
    [InlineData("### Trace IDs\n\nTRC-003\n", "TRC-003")]
    [InlineData("## Trace IDs\n\nTRC-001\n## Next Section\n", "TRC-001")]
    public void ExtractTraceIds_ReturnsValue_WhenPresentAsHeading(string body, string expected)
    {
        Assert.Equal(expected, IssueFieldValueInferrer.ExtractTraceIds(body));
    }

    [Fact]
    public void ExtractTraceIds_ReturnsNull_WhenHeadingValueIsTrcTbd()
    {
        var body = "## Trace IDs\nTRC-TBD\n";

        Assert.Null(IssueFieldValueInferrer.ExtractTraceIds(body));
    }

    [Fact]
    public void ExtractTraceIds_ReturnsNull_WhenValueIsTrcTbd()
    {
        var body = "Trace IDs: TRC-TBD\n";

        var value = IssueFieldValueInferrer.ExtractTraceIds(body);

        Assert.Null(value);
    }

    [Fact]
    public void ExtractTraceIds_ReturnsNull_WhenValueIsTrcTbdPlaceholder()
    {
        var body = "Trace IDs: TRC-TBD-QUALITY-GATES\n";

        var value = IssueFieldValueInferrer.ExtractTraceIds(body);

        Assert.Null(value);
    }

    [Fact]
    public void ExtractTraceIds_ReturnsNull_WhenBodyIsEmpty()
    {
        Assert.Null(IssueFieldValueInferrer.ExtractTraceIds(null));
        Assert.Null(IssueFieldValueInferrer.ExtractTraceIds(string.Empty));
    }

    [Theory]
    [InlineData("domain:platform",          "Platform Engineer", "Platform")]
    [InlineData("domain:architecture",      "Architect",         "Platform")]
    [InlineData("domain:auth",              "Platform Engineer", "Platform")]
    [InlineData("domain:security",          "Platform Engineer", "Platform")]
    [InlineData("domain:quality",           "QA/Test Engineer",  "Quality")]
    [InlineData("domain:documentation",     "Technical Writer",  "Documentation")]
    [InlineData("domain:project-management","Delivery Owner",    "Governance")]
    [InlineData("domain:scheduling",        "Domain Engineer",   "Product")]
    [InlineData("domain:ui",                "Domain Engineer",   "Product")]
    [InlineData("domain:crm",               "Domain Engineer",   "Product")]
    [InlineData("domain:trust",             "Domain Engineer",   "Product")]
    [InlineData("domain:practitioner",      "Domain Engineer",   "Product")]
    [InlineData("domain:relationships",     "Domain Engineer",   "Product")]
    [InlineData("domain:telegram",          "Domain Engineer",   "Product")]
    [InlineData("domain:telegram-bot",      "Domain Engineer",   "Product")]
    [InlineData("domain:telegram-miniapp",  "Domain Engineer",   "Product")]
    public void Infer_MapsOwnerRoleAndTeam_FromDomainLabel(string label, string expectedRole, string expectedTeam)
    {
        var result = IssueFieldValueInferrer.Infer([label], null, null);

        Assert.True(result.TryGetValue("Owner Role", out var role));
        Assert.Equal(expectedRole, role);

        Assert.True(result.TryGetValue("Team", out var team));
        Assert.Equal(expectedTeam, team);
    }

    [Theory]
    [InlineData("status:blocked",     "Blocked")]
    [InlineData("status:ready",       "Ready")]
    [InlineData("status:needs-info",  "Needs Info")]
    [InlineData("status:deferred",    "Needs Refinement")]
    public void Infer_MapsStatusLabel_ToReadinessField(string label, string expected)
    {
        var result = IssueFieldValueInferrer.Infer([label], null, null);

        Assert.True(result.TryGetValue("Readiness", out var value));
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData("status:blocked",     "Blocked")]
    [InlineData("status:in-progress", "In Progress")]
    [InlineData("status:ready",       "Ready")]
    public void Infer_MapsLifecycleStatusLabel_ToStatusField(string label, string expected)
    {
        var result = IssueFieldValueInferrer.Infer([label], null, null);

        Assert.True(result.TryGetValue("Status", out var value));
        Assert.Equal(expected, value);
    }

    [Fact]
    public void Infer_DoesNotMapInProgress_ToReadinessField()
    {
        var result = IssueFieldValueInferrer.Infer(["status:in-progress"], null, null);

        Assert.False(result.ContainsKey("Readiness"));
    }

    [Fact]
    public void Infer_OmitsReadiness_WhenNoStatusLabel()
    {
        var result = IssueFieldValueInferrer.Infer(["priority:P2", "type:feature"], null, null);

        Assert.False(result.ContainsKey("Readiness"));
    }

    [Fact]
    public void Infer_OmitsReadiness_WhenNoLabelsAtAll()
    {
        var result = IssueFieldValueInferrer.Infer([], null, null);

        Assert.False(result.ContainsKey("Readiness"));
    }

    [Fact]
    public void Infer_ProducesNoEntry_WhenNoRelevantLabels()
    {
        var result = IssueFieldValueInferrer.Infer(["status:blocked"], null, null);

        Assert.False(result.ContainsKey("Priority"));
        Assert.False(result.ContainsKey("Work Type"));
        Assert.False(result.ContainsKey("Domain"));
        Assert.False(result.ContainsKey("Size"));
        Assert.False(result.ContainsKey("Target Milestone"));
        Assert.False(result.ContainsKey("Trace IDs"));
    }

    // ---- PlanProjectFieldDriftOperation ----

    [Fact]
    public async Task Plan_ClassifiesMissing_AsSafeToApply()
    {
        var report = new ProjectFieldDriftReport
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            ProjectTitle = "Test",
            Findings = new[]
            {
                new ProjectFieldDriftFinding
                {
                    IssueNumber = 1,
                    FieldName = "Priority",
                    FieldType = "SingleSelect",
                    FindingType = ProjectFieldFindingType.Missing,
                    ExpectedValue = "P1",
                    Message = "Field is empty.",
                },
            },
        };

        var op = new PlanProjectFieldDriftOperation();
        var result = await op.ExecuteAsync(new PlanProjectFieldDriftCommand(report), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var action = result.Value!.Actions.Single();
        Assert.Equal(ProjectFieldActionClassification.SafeToApply, action.Classification);
        Assert.Equal("P1", action.ExpectedValue);
    }

    [Fact]
    public async Task Plan_ClassifiesMismatch_AsRequiresConfirmation()
    {
        var report = new ProjectFieldDriftReport
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            ProjectTitle = "Test",
            Findings = new[]
            {
                new ProjectFieldDriftFinding
                {
                    IssueNumber = 2,
                    FieldName = "Priority",
                    FieldType = "SingleSelect",
                    FindingType = ProjectFieldFindingType.Mismatch,
                    ExpectedValue = "P1",
                    ActualValue = "P2",
                    Message = "Mismatch.",
                },
            },
        };

        var op = new PlanProjectFieldDriftOperation();
        var result = await op.ExecuteAsync(new PlanProjectFieldDriftCommand(report), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var action = result.Value!.Actions.Single();
        Assert.Equal(ProjectFieldActionClassification.RequiresConfirmation, action.Classification);
    }

    [Fact]
    public async Task Plan_ClassifiesUnsupported_AsManualOnly()
    {
        var report = new ProjectFieldDriftReport
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            ProjectTitle = "Test",
            Findings = new[]
            {
                new ProjectFieldDriftFinding
                {
                    IssueNumber = 3,
                    FieldName = "Iteration",
                    FieldType = "Iteration",
                    FindingType = ProjectFieldFindingType.Unsupported,
                    Message = "Unsupported type.",
                },
            },
        };

        var op = new PlanProjectFieldDriftOperation();
        var result = await op.ExecuteAsync(new PlanProjectFieldDriftCommand(report), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var action = result.Value!.Actions.Single();
        Assert.Equal(ProjectFieldActionClassification.ManualOnly, action.Classification);
    }

    [Theory]
    [InlineData("Work Type", "Task")]
    [InlineData("Priority",  "P1")]
    [InlineData("Domain",    "Platform")]
    [InlineData("Size",      "M")]
    public async Task Plan_ClassifiesPhase2AFieldMissing_AsSafeToApply(string fieldName, string value)
    {
        var report = MakeReport(fieldName, ProjectFieldFindingType.Missing, value);

        var op = new PlanProjectFieldDriftOperation();
        var result = await op.ExecuteAsync(new PlanProjectFieldDriftCommand(report), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(ProjectFieldActionClassification.SafeToApply, result.Value!.Actions.Single().Classification);
    }

    [Fact]
    public async Task Plan_ClassifiesTargetMilestone_AsSafeToApply()
    {
        var report = MakeReport("Target Milestone", ProjectFieldFindingType.Missing, "M0 - Foundation");

        var op = new PlanProjectFieldDriftOperation();
        var result = await op.ExecuteAsync(new PlanProjectFieldDriftCommand(report), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var action = result.Value!.Actions.Single();
        Assert.Equal(ProjectFieldActionClassification.SafeToApply, action.Classification);
    }

    [Fact]
    public async Task Plan_ClassifiesTraceIds_PlaceholderOnly_AsManualOnly()
    {
        var report = MakeReport("Trace IDs", ProjectFieldFindingType.Missing, "TRC-TBD-GOVERNANCE");

        var op = new PlanProjectFieldDriftOperation();
        var result = await op.ExecuteAsync(new PlanProjectFieldDriftCommand(report), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var action = result.Value!.Actions.Single();
        Assert.Equal(ProjectFieldActionClassification.ManualOnly, action.Classification);
        Assert.Contains("placeholder", action.ClassificationReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Plan_ClassifiesTraceIds_MultiPlaceholderOnly_AsManualOnly()
    {
        var report = MakeReport("Trace IDs", ProjectFieldFindingType.Missing, "TRC-TBD-GOVERNANCE, TRC-TBD-QUALITY-GATES");

        var op = new PlanProjectFieldDriftOperation();
        var result = await op.ExecuteAsync(new PlanProjectFieldDriftCommand(report), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(ProjectFieldActionClassification.ManualOnly, result.Value!.Actions.Single().Classification);
    }

    [Fact]
    public async Task Plan_ClassifiesTraceIds_Mixed_AsRequiresConfirmation()
    {
        var report = MakeReport("Trace IDs", ProjectFieldFindingType.Missing, "TRC-001, TRC-TBD-GOVERNANCE");

        var op = new PlanProjectFieldDriftOperation();
        var result = await op.ExecuteAsync(new PlanProjectFieldDriftCommand(report), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(ProjectFieldActionClassification.RequiresConfirmation, result.Value!.Actions.Single().Classification);
    }

    [Fact]
    public async Task Plan_ClassifiesTraceIds_RealOnly_AsManualOnly_Deferred()
    {
        var report = MakeReport("Trace IDs", ProjectFieldFindingType.Missing, "TRC-001, TRC-007");

        var op = new PlanProjectFieldDriftOperation();
        var result = await op.ExecuteAsync(new PlanProjectFieldDriftCommand(report), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var action = result.Value!.Actions.Single();
        Assert.Equal(ProjectFieldActionClassification.ManualOnly, action.Classification);
        Assert.Contains("deferred", action.ClassificationReason, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Target Milestone", "Ready")]
    [InlineData("Readiness",        "Ready")]
    [InlineData("Risk",             "Medium")]
    [InlineData("Owner Role",       "Platform Engineer")]
    [InlineData("Team",             "Platform")]
    public async Task Plan_ClassifiesPhase2BFieldMissing_AsSafeToApply(string fieldName, string value)
    {
        var report = MakeReport(fieldName, ProjectFieldFindingType.Missing, value);

        var op = new PlanProjectFieldDriftOperation();
        var result = await op.ExecuteAsync(new PlanProjectFieldDriftCommand(report), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(ProjectFieldActionClassification.SafeToApply, result.Value!.Actions.Single().Classification);
    }

    [Theory]
    [InlineData("Iteration")]
    [InlineData("Quarter")]
    public async Task Plan_ClassifiesKnownDeferredField_AsManualOnly(string fieldName)
    {
        var report = MakeReport(fieldName, ProjectFieldFindingType.Missing, "SomeValue");

        var op = new PlanProjectFieldDriftOperation();
        var result = await op.ExecuteAsync(new PlanProjectFieldDriftCommand(report), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(ProjectFieldActionClassification.ManualOnly, result.Value!.Actions.Single().Classification);
    }

    // ---- ApplyProjectFieldDriftOperation ----

    [Fact]
    public async Task Apply_WithoutConfirm_PerformsNoDryRunMutations()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectFieldsWithOptions", ProjectFieldsJson(
            ("PVTSSF_P", "Priority", "SINGLE_SELECT", [("PVTSO_P1", "P1"), ("PVTSO_P2", "P2")])));
        var plan = MakePlan(new ProjectFieldDriftAction
        {
            IssueNumber = 1,
            ProjectItemId = "PVTI_1",
            FieldName = "Priority",
            FindingType = ProjectFieldFindingType.Missing,
            Classification = ProjectFieldActionClassification.SafeToApply,
            ExpectedValue = "P1",
        }, projectNodeId: "PVT_1");

        var op = new ApplyProjectFieldDriftOperation(graphQl);
        var result = await op.ExecuteAsync(new ApplyProjectFieldDriftCommand(plan, Confirm: false), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(graphQl.MutationCalls);
        Assert.True(result.Value!.DryRun);
        Assert.Equal(1, result.Value!.Skipped); // DryRun status counts as Skipped in summary
    }

    [Fact]
    public async Task Apply_WithConfirm_MutatesApprovedPhase2AFields()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectFieldsWithOptions", ProjectFieldsJson(
            ("PVTSSF_P", "Priority", "SINGLE_SELECT", [("PVTSO_P1", "P1"), ("PVTSO_P2", "P2")])));
        graphQl.SetupMutation("UpdateProjectFieldValue", """{"data":{"updateProjectV2ItemFieldValue":{"projectV2Item":{"id":"PVTI_1"}}}}""");

        var plan = MakePlan(new ProjectFieldDriftAction
        {
            IssueNumber = 1,
            ProjectItemId = "PVTI_1",
            FieldName = "Priority",
            FindingType = ProjectFieldFindingType.Missing,
            Classification = ProjectFieldActionClassification.SafeToApply,
            ExpectedValue = "P1",
        }, projectNodeId: "PVT_1");

        var op = new ApplyProjectFieldDriftOperation(graphQl);
        var result = await op.ExecuteAsync(new ApplyProjectFieldDriftCommand(plan, Confirm: true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(graphQl.MutationCalls);
        Assert.Equal("UpdateProjectFieldValue", graphQl.MutationCalls[0].OperationName);
        Assert.Equal(1, result.Value!.Applied);
        Assert.Equal(0, result.Value!.Failed);
    }

    [Fact]
    public async Task Apply_WithConfirm_SkipsNonPhase2AFields()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectFieldsWithOptions", ProjectFieldsJson(
            ("PVTSSF_P", "Priority", "SINGLE_SELECT", [("PVTSO_P1", "P1")])));
        graphQl.SetupMutation("UpdateProjectFieldValue", """{"data":{"updateProjectV2ItemFieldValue":{"projectV2Item":{"id":"PVTI_1"}}}}""");

        var plan = MakePlan(
            new[]
            {
                new ProjectFieldDriftAction
                {
                    IssueNumber = 1, ProjectItemId = "PVTI_1",
                    FieldName = "Priority", FindingType = ProjectFieldFindingType.Missing,
                    Classification = ProjectFieldActionClassification.SafeToApply, ExpectedValue = "P1",
                },
                new ProjectFieldDriftAction
                {
                    IssueNumber = 2, ProjectItemId = "PVTI_2",
                    FieldName = "Trace IDs", FindingType = ProjectFieldFindingType.Missing,
                    Classification = ProjectFieldActionClassification.SafeToApply, ExpectedValue = "TRC-001",
                },
            },
            projectNodeId: "PVT_1");

        var op = new ApplyProjectFieldDriftOperation(graphQl);
        var result = await op.ExecuteAsync(new ApplyProjectFieldDriftCommand(plan, Confirm: true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(graphQl.MutationCalls); // Only Priority mutated, Trace IDs skipped
        Assert.Equal(1, result.Value!.Applied);
        Assert.Equal(1, result.Value!.Skipped); // Trace IDs skipped by policy
    }

    [Fact]
    public async Task Apply_WithConfirm_SkipsManualOnlyActions()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectFieldsWithOptions", ProjectFieldsJson(
            ("PVTSSF_P", "Priority", "SINGLE_SELECT", [("PVTSO_P1", "P1")])));

        var plan = MakePlan(new ProjectFieldDriftAction
        {
            IssueNumber = 1, ProjectItemId = "PVTI_1",
            FieldName = "Priority", FindingType = ProjectFieldFindingType.Missing,
            Classification = ProjectFieldActionClassification.ManualOnly,
            ExpectedValue = "P1", ClassificationReason = "Deferred.",
        }, projectNodeId: "PVT_1");

        var op = new ApplyProjectFieldDriftOperation(graphQl);
        var result = await op.ExecuteAsync(new ApplyProjectFieldDriftCommand(plan, Confirm: true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(graphQl.MutationCalls);
        Assert.Equal(0, result.Value!.Applied);
        Assert.Equal(1, result.Value!.Skipped);
    }

    [Fact]
    public async Task Apply_WithConfirm_ReportsUnresolvable_WhenOptionNotFound()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectFieldsWithOptions", ProjectFieldsJson(
            ("PVTSSF_P", "Priority", "SINGLE_SELECT", [("PVTSO_P2", "P2")]))); // P1 not present

        var plan = MakePlan(new ProjectFieldDriftAction
        {
            IssueNumber = 1, ProjectItemId = "PVTI_1",
            FieldName = "Priority", FindingType = ProjectFieldFindingType.Missing,
            Classification = ProjectFieldActionClassification.SafeToApply, ExpectedValue = "P1",
        }, projectNodeId: "PVT_1");

        var op = new ApplyProjectFieldDriftOperation(graphQl);
        var result = await op.ExecuteAsync(new ApplyProjectFieldDriftCommand(plan, Confirm: true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(graphQl.MutationCalls);
        Assert.Equal(0, result.Value!.Failed);        // no runtime error
        Assert.Equal(1, result.Value!.Unresolvable);  // schema gap
        Assert.Equal("Unresolvable", result.Value!.Results.First().Status);
        Assert.Contains("P1", result.Value!.Results.First().Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Apply_FailsEarly_WhenProjectNodeIdMissing()
    {
        var graphQl = new FakeGraphQlClient();
        var plan = MakePlan(new ProjectFieldDriftAction
        {
            IssueNumber = 1, ProjectItemId = "PVTI_1",
            FieldName = "Priority", Classification = ProjectFieldActionClassification.SafeToApply,
            ExpectedValue = "P1",
        }, projectNodeId: null); // no project node ID

        var op = new ApplyProjectFieldDriftOperation(graphQl);
        var result = await op.ExecuteAsync(new ApplyProjectFieldDriftCommand(plan, Confirm: true), CancellationToken.None);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task Apply_DryRun_ReportsUnresolvable_WhenOptionNotFound()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectFieldsWithOptions", ProjectFieldsJson(
            ("PVTSSF_P", "Priority", "SINGLE_SELECT", [("PVTSO_P2", "P2")]))); // P1 not present

        var plan = MakePlan(new ProjectFieldDriftAction
        {
            IssueNumber = 1, ProjectItemId = "PVTI_1",
            FieldName = "Priority", Classification = ProjectFieldActionClassification.SafeToApply,
            ExpectedValue = "P1",
        }, projectNodeId: "PVT_1");

        var op = new ApplyProjectFieldDriftOperation(graphQl);
        var result = await op.ExecuteAsync(new ApplyProjectFieldDriftCommand(plan, Confirm: false), CancellationToken.None);

        // Dry-run still validates resolvability: unresolvable option → Unresolvable status (not DryRun)
        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.Failed);
        Assert.Equal(1, result.Value!.Unresolvable);
        Assert.Empty(graphQl.MutationCalls);
    }

    [Fact]
    public async Task Apply_OptionLookup_IsCaseInsensitive()
    {
        var graphQl = new FakeGraphQlClient();
        // Project stores option as lowercase "platform"; inferrer produces "Platform"
        graphQl.SetupQuery("ProjectFieldsWithOptions", ProjectFieldsJson(
            ("PVTSSF_D", "Domain", "SINGLE_SELECT", [("PVTSO_P", "platform")])));
        graphQl.SetupMutation("UpdateProjectFieldValue",
            "{\"data\":{\"updateProjectV2ItemFieldValue\":{\"projectV2Item\":{\"id\":\"PVTI_1\"}}}}");

        var plan = MakePlan(new ProjectFieldDriftAction
        {
            IssueNumber = 1, ProjectItemId = "PVTI_1",
            FieldName = "Domain", FindingType = ProjectFieldFindingType.Missing,
            Classification = ProjectFieldActionClassification.SafeToApply, ExpectedValue = "Platform",
        }, projectNodeId: "PVT_1");

        var op = new ApplyProjectFieldDriftOperation(graphQl);
        var result = await op.ExecuteAsync(new ApplyProjectFieldDriftCommand(plan, Confirm: true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(graphQl.MutationCalls); // resolved despite case mismatch
        Assert.Equal(1, result.Value!.Applied);
        Assert.Equal(0, result.Value!.Unresolvable);
    }

    [Fact]
    public async Task Apply_SummaryCountsAreCorrect_MixedResults()
    {
        var graphQl = new FakeGraphQlClient();
        // Domain has "platform" but not "architecture"
        graphQl.SetupQuery("ProjectFieldsWithOptions", ProjectFieldsJson(
            ("PVTSSF_P", "Priority",  "SINGLE_SELECT", [("PVTSO_P1", "P1")]),
            ("PVTSSF_D", "Domain",    "SINGLE_SELECT", [("PVTSO_PL", "platform")])));
        graphQl.SetupMutation("UpdateProjectFieldValue",
            "{\"data\":{\"updateProjectV2ItemFieldValue\":{\"projectV2Item\":{\"id\":\"PVTI_1\"}}}}");

        var plan = MakePlan(
            new[]
            {
                new ProjectFieldDriftAction
                {
                    IssueNumber = 1, ProjectItemId = "PVTI_1",
                    FieldName = "Priority", Classification = ProjectFieldActionClassification.SafeToApply,
                    ExpectedValue = "P1",
                },
                new ProjectFieldDriftAction
                {
                    IssueNumber = 2, ProjectItemId = "PVTI_2",
                    FieldName = "Domain", Classification = ProjectFieldActionClassification.SafeToApply,
                    ExpectedValue = "Architecture", // missing option
                },
                new ProjectFieldDriftAction
                {
                    IssueNumber = 3, ProjectItemId = "PVTI_3",
                    FieldName = "Target Milestone", Classification = ProjectFieldActionClassification.ManualOnly,
                    ExpectedValue = "M0", ClassificationReason = "Deferred.",
                },
            },
            projectNodeId: "PVT_1");

        var op = new ApplyProjectFieldDriftOperation(graphQl);
        var result = await op.ExecuteAsync(new ApplyProjectFieldDriftCommand(plan, Confirm: true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.Applied);       // Priority
        Assert.Equal(1, result.Value!.Unresolvable);  // Domain Architecture missing
        Assert.Equal(1, result.Value!.Skipped);       // Target Milestone ManualOnly
        Assert.Equal(0, result.Value!.Failed);        // no runtime error
    }

    // ---- DetectProjectFieldDriftOperation (GraphQL fake) ----

    [Fact]
    public async Task Detect_EmitsMissingFinding_WhenFieldEmptyAndValueInferred()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectV2ByTitle", ProjectJson("PVT_123", "FlowOS Roadmap"));
        graphQl.SetupQuery("ProjectItemsWithFieldValues", SingleItemPage(
            issueNumber: 10,
            title: "Test issue",
            labels: ["priority:P1", "type:task"],
            milestone: null,
            body: null,
            fieldValues: []));
        graphQl.SetupQuery("IssueMetadataBatch", IssueMetadataResponse(
            issueNumber: 10, title: "Test issue",
            labels: ["priority:P1", "type:task"], milestone: null, body: null));

        var fieldMap = new FlowOSProjectFieldMap
        {
            ProjectTitle = "FlowOS Roadmap",
            Fields = new[]
            {
                new FlowOSProjectFieldDefinition { Name = "Priority", FieldType = "SingleSelect" },
            },
        };

        var op = BuildOperation(graphQl, fieldMap);
        var result = await op.ExecuteAsync(
            new DetectProjectFieldDriftCommand(
                new GitHubRepositoryRef("org", "repo"),
                "FlowOS Roadmap",
                WriteTempFieldMap(fieldMap)),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var finding = result.Value!.Findings.Single(f => f.IssueNumber == 10 && f.FieldName == "Priority");
        Assert.Equal(ProjectFieldFindingType.Missing, finding.FindingType);
        Assert.Equal("P1", finding.ExpectedValue);
    }

    [Fact]
    public async Task Detect_EmitsMismatchFinding_WhenFieldDiffersFromInferred()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectV2ByTitle", ProjectJson("PVT_1", "FlowOS Roadmap"));
        graphQl.SetupQuery("ProjectItemsWithFieldValues", SingleItemPage(
            issueNumber: 20,
            title: "Mismatch issue",
            labels: ["priority:P1"],
            milestone: null,
            body: null,
            fieldValues: [("Priority", "P3")]));
        graphQl.SetupQuery("IssueMetadataBatch", IssueMetadataResponse(
            issueNumber: 20, title: "Mismatch issue",
            labels: ["priority:P1"], milestone: null, body: null));

        var fieldMap = new FlowOSProjectFieldMap
        {
            ProjectTitle = "FlowOS Roadmap",
            Fields = new[]
            {
                new FlowOSProjectFieldDefinition { Name = "Priority", FieldType = "SingleSelect" },
            },
        };

        var op = BuildOperation(graphQl, fieldMap);
        var result = await op.ExecuteAsync(
            new DetectProjectFieldDriftCommand(
                new GitHubRepositoryRef("org", "repo"),
                "FlowOS Roadmap",
                WriteTempFieldMap(fieldMap)),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var finding = result.Value!.Findings.Single(f => f.IssueNumber == 20 && f.FieldName == "Priority");
        Assert.Equal(ProjectFieldFindingType.Mismatch, finding.FindingType);
        Assert.Equal("P1", finding.ExpectedValue);
        Assert.Equal("P3", finding.ActualValue);
    }

    [Fact]
    public async Task Detect_EmitsUnsupportedFinding_WhenFieldTypeNotSingleSelectOrText()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectV2ByTitle", ProjectJson("PVT_1", "FlowOS Roadmap"));
        graphQl.SetupQuery("ProjectItemsWithFieldValues", SingleItemPage(
            issueNumber: 30,
            title: "Unsupported issue",
            labels: [],
            milestone: null,
            body: null,
            fieldValues: []));
        graphQl.SetupQuery("IssueMetadataBatch", IssueMetadataResponse(
            issueNumber: 30, title: "Unsupported issue",
            labels: [], milestone: null, body: null));

        var fieldMap = new FlowOSProjectFieldMap
        {
            ProjectTitle = "FlowOS Roadmap",
            Fields = new[]
            {
                new FlowOSProjectFieldDefinition { Name = "Iteration", FieldType = "Iteration" },
            },
        };

        var op = BuildOperation(graphQl, fieldMap);
        var result = await op.ExecuteAsync(
            new DetectProjectFieldDriftCommand(
                new GitHubRepositoryRef("org", "repo"),
                "FlowOS Roadmap",
                WriteTempFieldMap(fieldMap)),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var finding = result.Value!.Findings.Single(f => f.IssueNumber == 30 && f.FieldName == "Iteration");
        Assert.Equal(ProjectFieldFindingType.Unsupported, finding.FindingType);
    }

    // ---- embedded ID shortcuts ----

    [Fact]
    public async Task Detect_SkipsProjectResolve_WhenProjectNodeIdEmbeddedInFieldMap()
    {
        var graphQl = new FakeGraphQlClient();
        // ProjectV2ByTitle is NOT set up — the test asserts it is never called
        graphQl.SetupQuery("ProjectItemsWithFieldValues", SingleItemPage(
            issueNumber: 10, title: "T",
            labels: ["priority:P1", "type:task"],
            milestone: null, body: null, fieldValues: []));
        graphQl.SetupQuery("IssueMetadataBatch", IssueMetadataResponse(
            issueNumber: 10, title: "T",
            labels: ["priority:P1", "type:task"], milestone: null, body: null));

        var fieldMap = new FlowOSProjectFieldMap
        {
            ProjectTitle = "FlowOS Roadmap",
            ProjectNodeId = "PVT_EMBEDDED",
            Fields = [new FlowOSProjectFieldDefinition { Name = "Priority", FieldType = "SingleSelect" }],
        };

        var op = BuildOperation(graphQl, fieldMap);
        var result = await op.ExecuteAsync(
            new DetectProjectFieldDriftCommand(
                new GitHubRepositoryRef("org", "repo"),
                "FlowOS Roadmap",
                WriteTempFieldMap(fieldMap)),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain("ProjectV2ByTitle", graphQl.QueryCalls.Select(c => c.OperationName));
    }

    [Fact]
    public async Task Detect_PropagatesFieldNodeId_IntoFinding()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectV2ByTitle", ProjectJson("PVT_1", "FlowOS Roadmap"));
        graphQl.SetupQuery("ProjectItemsWithFieldValues", SingleItemPage(
            issueNumber: 10, title: "T",
            labels: ["priority:P1"], milestone: null, body: null, fieldValues: []));
        graphQl.SetupQuery("IssueMetadataBatch", IssueMetadataResponse(
            issueNumber: 10, title: "T",
            labels: ["priority:P1"], milestone: null, body: null));

        var fieldMap = new FlowOSProjectFieldMap
        {
            ProjectTitle = "FlowOS Roadmap",
            Fields =
            [
                new FlowOSProjectFieldDefinition
                {
                    Name = "Priority", FieldType = "SingleSelect",
                    FieldNodeId = "PVTSSF_PRIORITY",
                    OptionNodeIds = new Dictionary<string, string> { ["P1"] = "OPT_P1" },
                },
            ],
        };

        var op = BuildOperation(graphQl, fieldMap);
        var result = await op.ExecuteAsync(
            new DetectProjectFieldDriftCommand(
                new GitHubRepositoryRef("org", "repo"),
                "FlowOS Roadmap",
                WriteTempFieldMap(fieldMap)),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var finding = result.Value!.Findings.Single(f => f.FieldName == "Priority");
        Assert.Equal("PVTSSF_PRIORITY", finding.FieldNodeId);
        Assert.Equal("OPT_P1", finding.OptionNodeIds["P1"]);
    }

    [Fact]
    public async Task Apply_SkipsFieldResolutionQuery_WhenAllActionsHaveEmbeddedIds()
    {
        var graphQl = new FakeGraphQlClient();
        // ProjectFieldsWithOptions is NOT set up — the test asserts it is never queried
        graphQl.SetupMutation("UpdateProjectFieldValue",
            """{"data":{"updateProjectV2ItemFieldValue":{"projectV2Item":{"id":"PVTI_1"}}}}""");

        var plan = MakePlan(new ProjectFieldDriftAction
        {
            IssueNumber = 1,
            ProjectItemId = "PVTI_1",
            FieldName = "Priority",
            FindingType = ProjectFieldFindingType.Missing,
            Classification = ProjectFieldActionClassification.SafeToApply,
            ExpectedValue = "P1",
            FieldNodeId = "PVTSSF_PRIORITY",
            OptionNodeIds = new Dictionary<string, string> { ["P1"] = "OPT_P1" },
        }, projectNodeId: "PVT_1");

        var op = new ApplyProjectFieldDriftOperation(graphQl);
        var result = await op.ExecuteAsync(new ApplyProjectFieldDriftCommand(plan, Confirm: true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.Applied);
        Assert.DoesNotContain("ProjectFieldsWithOptions", graphQl.QueryCalls.Select(c => c.OperationName));
    }

    [Fact]
    public async Task Apply_FallsBackToApiResolution_WhenAnyActionLacksEmbeddedFieldId()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectFieldsWithOptions", ProjectFieldsJson(
            ("PVTSSF_P", "Priority", "SINGLE_SELECT", [("PVTSO_P1", "P1")])));
        graphQl.SetupMutation("UpdateProjectFieldValue",
            """{"data":{"updateProjectV2ItemFieldValue":{"projectV2Item":{"id":"PVTI_1"}}}}""");

        var plan = MakePlan(new ProjectFieldDriftAction
        {
            IssueNumber = 1,
            ProjectItemId = "PVTI_1",
            FieldName = "Priority",
            FindingType = ProjectFieldFindingType.Missing,
            Classification = ProjectFieldActionClassification.SafeToApply,
            ExpectedValue = "P1",
            // FieldNodeId deliberately absent → should fall back to API
        }, projectNodeId: "PVT_1");

        var op = new ApplyProjectFieldDriftOperation(graphQl);
        var result = await op.ExecuteAsync(new ApplyProjectFieldDriftCommand(plan, Confirm: true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.Applied);
        Assert.Contains("ProjectFieldsWithOptions", graphQl.QueryCalls.Select(c => c.OperationName));
    }

    // ---- helpers ----

    private static DetectProjectFieldDriftOperation BuildOperation(FakeGraphQlClient graphQl, FlowOSProjectFieldMap fieldMap)
    {
        var projectService = new FakeProjectService(graphQl);
        var reader = new FakeFieldMapReader(fieldMap);
        return new DetectProjectFieldDriftOperation(projectService, graphQl, graphQl, reader);
    }

    private static string WriteTempFieldMap(FlowOSProjectFieldMap fieldMap)
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(fieldMap));
        return path;
    }

    private static string ProjectJson(string projectId, string title) => $$"""
        {
          "user": { "projectsV2": { "nodes": [{ "id": "{{projectId}}", "title": "{{title}}" }] } },
          "organization": { "projectsV2": { "nodes": [] } }
        }
        """;

    private static string SingleItemPage(
        int issueNumber, string title,
        string[] labels, string? milestone, string? body,
        (string name, string value)[] fieldValues)
    {
        var fvJson = string.Join(",", fieldValues.Select(fv => $$$"""
            {"field":{"name":"{{{fv.name}}}"},"name":"{{{fv.value}}}"}
            """));

        return $$"""
            {
              "node": {
                "items": {
                  "pageInfo": { "hasNextPage": false, "endCursor": null },
                  "nodes": [
                    {
                      "id": "PVTI_1",
                      "content": { "__typename": "Issue", "number": {{issueNumber}} },
                      "fieldValues": { "nodes": [{{fvJson}}] }
                    }
                  ]
                }
              }
            }
            """;
    }

    private static string IssueMetadataResponse(
        int issueNumber, string title, string[] labels, string? milestone, string? body)
    {
        var labelJson = string.Join(",", labels.Select(l => $$$"""{"name":"{{{l}}}"}"""));
        var milestoneJson = milestone is not null ? $$$"""{"title":"{{{milestone}}}"}""" : "null";
        var bodyJson = body is not null ? $$$""""{{{body.Replace("\"", "\\\"")}}}"""" : "null";
        return $$"""
            {
              "repository": {
                "i{{issueNumber}}": {
                  "number": {{issueNumber}},
                  "title": "{{title}}",
                  "body": {{bodyJson}},
                  "labels": { "nodes": [{{labelJson}}] },
                  "milestone": {{milestoneJson}}
                }
              }
            }
            """;
    }

    // Minimal fakes for project service and field map reader

    private sealed class FakeProjectService : Abstraction.IGitHubProjectService
    {
        private readonly FakeGraphQlClient _graphQl;

        public FakeProjectService(FakeGraphQlClient graphQl) => _graphQl = graphQl;

        public async Task<Common.Result<Models.GitHubProjectRef>> ResolveProjectAsync(
            string owner, string projectTitle, CancellationToken cancellationToken)
        {
            var r = await _graphQl.QueryAsync("ProjectV2ByTitle", string.Empty, null, cancellationToken);
            if (r.IsFailure) return Common.Result<Models.GitHubProjectRef>.Failure(r.Errors);
            var id = FindId(r.Value!.Data, projectTitle);
            return id is null
                ? Common.Result<Models.GitHubProjectRef>.Failure($"Project '{projectTitle}' not found.")
                : Common.Result<Models.GitHubProjectRef>.Success(
                    new Models.GitHubProjectRef(owner, projectTitle, new Models.GitHubNodeId(id)));
        }

        private static string? FindId(System.Text.Json.JsonElement data, string title)
        {
            foreach (var scope in new[] { "user", "organization" })
            {
                if (!data.TryGetProperty(scope, out var s)) continue;
                foreach (var n in s.GetProperty("projectsV2").GetProperty("nodes").EnumerateArray())
                    if (n.GetProperty("title").GetString() == title)
                        return n.GetProperty("id").GetString();
            }
            return null;
        }

        public Task<Common.Result<IReadOnlyList<Models.GitHubProjectFieldDefinition>>> ListProjectFieldsAsync(Models.GitHubProjectRef project, CancellationToken cancellationToken)
            => Task.FromResult(Common.Result<IReadOnlyList<Models.GitHubProjectFieldDefinition>>.Success(Array.Empty<Models.GitHubProjectFieldDefinition>()));
        public Task<Common.Result<IReadOnlyList<Models.GitHubProjectIssueItemInfo>>> ListIssueProjectItemsAsync(Models.GitHubProjectRef project, CancellationToken cancellationToken)
            => Task.FromResult(Common.Result<IReadOnlyList<Models.GitHubProjectIssueItemInfo>>.Success(Array.Empty<Models.GitHubProjectIssueItemInfo>()));
        public Task<Common.Result<string>> AddItemToProjectAsync(Models.GitHubProjectRef project, Models.GitHubNodeId itemNodeId, CancellationToken cancellationToken)
            => Task.FromResult(Common.Result<string>.Success("ITEM_NEW"));
        public Task<Common.Result> SetProjectFieldValueAsync(string projectItemId, string fieldName, string value, CancellationToken cancellationToken)
            => Task.FromResult(Common.Result.Success());
        public Task<Common.Result> ValidateProjectAssignmentAsync(Models.GitHubRepositoryRef repository, int issueNumber, string requiredProjectTitle, CancellationToken cancellationToken)
            => Task.FromResult(Common.Result.Success());
        public Task<Common.Result<bool>> CheckProjectWriteCapabilityAsync(Models.GitHubProjectRef project, CancellationToken cancellationToken)
            => Task.FromResult(Common.Result<bool>.Success(true));
    }

    private sealed class FakeFieldMapReader : FlowOS.Tools.GitHub.LocalRules.IFlowOSProjectFieldMapReader
    {
        private readonly FlowOSProjectFieldMap _map;
        public FakeFieldMapReader(FlowOSProjectFieldMap map) => _map = map;
        public Task<Common.Result<FlowOSProjectFieldMap>> ReadAsync(string filePath, CancellationToken cancellationToken)
            => Task.FromResult(Common.Result<FlowOSProjectFieldMap>.Success(_map));
    }

    private static ProjectFieldDriftReport MakeReport(string fieldName, ProjectFieldFindingType findingType, string? expectedValue) =>
        new()
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            ProjectTitle = "Test",
            Findings = new[]
            {
                new ProjectFieldDriftFinding
                {
                    IssueNumber = 1,
                    FieldName = fieldName,
                    FieldType = "SingleSelect",
                    FindingType = findingType,
                    ExpectedValue = expectedValue,
                    Message = "Test finding.",
                },
            },
        };

    private static ProjectFieldDriftPlan MakePlan(params ProjectFieldDriftAction[] actions) =>
        new()
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            ProjectTitle = "Test",
            Actions = actions,
        };

    private static ProjectFieldDriftPlan MakePlan(ProjectFieldDriftAction action, string? projectNodeId) =>
        new()
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            ProjectTitle = "Test",
            ProjectNodeId = projectNodeId,
            Actions = new[] { action },
        };

    private static ProjectFieldDriftPlan MakePlan(ProjectFieldDriftAction[] actions, string? projectNodeId) =>
        new()
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            ProjectTitle = "Test",
            ProjectNodeId = projectNodeId,
            Actions = actions,
        };

    /// <summary>
    /// Builds a ProjectFieldsWithOptions response JSON for the apply tests.
    /// Each field is (id, name, dataType, options[]) where options is (optionId, optionName).
    /// </summary>
    private static string ProjectFieldsJson(
        params (string FieldId, string Name, string DataType, (string OptionId, string OptionName)[] Options)[] fields)
    {
        var nodes = string.Join(",", fields.Select(f =>
        {
            var opts = string.Join(",", f.Options.Select(
                o => "{\"id\":\"" + o.OptionId + "\",\"name\":\"" + o.OptionName + "\"}"));
            return "{\"id\":\"" + f.FieldId + "\",\"name\":\"" + f.Name
                   + "\",\"dataType\":\"" + f.DataType + "\",\"options\":[" + opts + "]}";
        }));
        return "{\"node\":{\"fields\":{\"nodes\":[" + nodes + "]}}}";
    }
}
