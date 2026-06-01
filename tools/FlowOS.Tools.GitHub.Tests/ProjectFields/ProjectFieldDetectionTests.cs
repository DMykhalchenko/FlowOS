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

    [Fact]
    public void ExtractTraceIds_ReturnsNull_WhenValueIsTrcTbd()
    {
        var body = "Trace IDs: TRC-TBD\n";

        var value = IssueFieldValueInferrer.ExtractTraceIds(body);

        Assert.Null(value);
    }

    [Fact]
    public void ExtractTraceIds_ReturnsNull_WhenBodyIsEmpty()
    {
        Assert.Null(IssueFieldValueInferrer.ExtractTraceIds(null));
        Assert.Null(IssueFieldValueInferrer.ExtractTraceIds(string.Empty));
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

    // ---- helpers ----

    private static DetectProjectFieldDriftOperation BuildOperation(FakeGraphQlClient graphQl, FlowOSProjectFieldMap fieldMap)
    {
        var projectService = new FakeProjectService(graphQl);
        var reader = new FakeFieldMapReader(fieldMap);
        return new DetectProjectFieldDriftOperation(projectService, graphQl, reader);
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
        var labelJson = string.Join(",", labels.Select(l => $$$"""{"name":"{{{l}}}"}"""));
        var milestoneJson = milestone is not null ? $$$"""{"title":"{{{milestone}}}"}""" : "null";
        var bodyJson = body is not null ? $$$""""{{{body.Replace("\"", "\\\"")}}}"""" : "null";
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
                      "content": {
                        "number": {{issueNumber}},
                        "title": "{{title}}",
                        "state": "OPEN",
                        "body": {{bodyJson}},
                        "labels": { "nodes": [{{labelJson}}] },
                        "milestone": {{milestoneJson}}
                      },
                      "fieldValues": { "nodes": [{{fvJson}}] }
                    }
                  ]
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
        public Task<Common.Result> AddItemToProjectAsync(Models.GitHubProjectRef project, Models.GitHubNodeId itemNodeId, CancellationToken cancellationToken)
            => Task.FromResult(Common.Result.Success());
        public Task<Common.Result> SetProjectFieldValueAsync(string projectItemId, string fieldName, string value, CancellationToken cancellationToken)
            => Task.FromResult(Common.Result.Success());
        public Task<Common.Result> ValidateProjectAssignmentAsync(Models.GitHubRepositoryRef repository, int issueNumber, string requiredProjectTitle, CancellationToken cancellationToken)
            => Task.FromResult(Common.Result.Success());
    }

    private sealed class FakeFieldMapReader : FlowOS.Tools.GitHub.LocalRules.IFlowOSProjectFieldMapReader
    {
        private readonly FlowOSProjectFieldMap _map;
        public FakeFieldMapReader(FlowOSProjectFieldMap map) => _map = map;
        public Task<Common.Result<FlowOSProjectFieldMap>> ReadAsync(string filePath, CancellationToken cancellationToken)
            => Task.FromResult(Common.Result<FlowOSProjectFieldMap>.Success(_map));
    }
}
