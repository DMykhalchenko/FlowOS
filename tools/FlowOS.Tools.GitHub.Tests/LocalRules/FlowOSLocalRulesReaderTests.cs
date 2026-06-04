using FlowOS.Tools.GitHub.LocalRules;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.LocalRules;

public sealed class FlowOSLocalRulesReaderTests
{
    private static LocalRulesReaderOptions OptionsForTestData(string tempDir) => new()
    {
        IssueTemplatesDirectory = Path.Combine(tempDir, ".github", "ISSUE_TEMPLATE"),
        PullRequestTemplatePath = Path.Combine(tempDir, ".github", "pull_request_template.md"),
        BacklogMapPath = Path.Combine(tempDir, "backlog-map.flowos.json"),
        LabelTaxonomyPath = Path.Combine(tempDir, "label-taxonomy.flowos.json"),
        MilestoneRoadmapPath = Path.Combine(tempDir, "milestones.flowos.json"),
        ProjectFieldMapPath = Path.Combine(tempDir, "project-fields.flowos.json"),
    };

    private static string MinimalBacklogMap => @"{
  ""Generated"": ""2026-05-31"",
  ""Repository"": ""DMykhalchenko/FlowOS"",
  ""Groups"": [],
  ""OpenDecisions"": []
}";

    private static string MinimalIssueTemplate => @"name: Task
description: A test task template
title: ""[Task] ""
labels: [""type:task""]
body:
  - type: input
    id: parent
    attributes:
      label: Parent relation
    validations:
      required: true
  - type: textarea
    id: objective
    attributes:
      label: Task objective
    validations:
      required: true
";

    [Fact]
    public async Task ReadAsync_ReturnsSuccess_WhenRequiredFilesExist()
    {
        var tempDir = CreateTempDir();
        try
        {
            WriteIssueTemplate(tempDir, "task.yml", MinimalIssueTemplate);
            WritePrTemplate(tempDir);
            WriteBacklogMap(tempDir, MinimalBacklogMap);

            var reader = CreateReader();
            var options = OptionsForTestData(tempDir);
            options = options with
            {
                LabelTaxonomyPath = null,
                MilestoneRoadmapPath = null,
                ProjectFieldMapPath = null,
            };

            var result = await reader.ReadAsync(options, CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.NotNull(result.Value);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_ReturnsFailure_WhenBacklogMapMissing()
    {
        var tempDir = CreateTempDir();
        try
        {
            WriteIssueTemplate(tempDir, "task.yml", MinimalIssueTemplate);
            WritePrTemplate(tempDir);

            var reader = CreateReader();
            var options = OptionsForTestData(tempDir);
            options = options with
            {
                BacklogMapPath = Path.Combine(tempDir, "nonexistent.json"),
                LabelTaxonomyPath = null,
                MilestoneRoadmapPath = null,
                ProjectFieldMapPath = null,
            };

            var result = await reader.ReadAsync(options, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Contains(result.Errors, e => e.Contains("Required file not found"));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_UsesEmbeddedDefaults_WhenOptionalLabelTaxonomyPathPointsToMissingFile()
    {
        var tempDir = CreateTempDir();
        try
        {
            WriteIssueTemplate(tempDir, "task.yml", MinimalIssueTemplate);
            WritePrTemplate(tempDir);
            WriteBacklogMap(tempDir, MinimalBacklogMap);

            var reader = CreateReader();
            var options = OptionsForTestData(tempDir);
            options = options with
            {
                LabelTaxonomyPath = Path.Combine(tempDir, "missing-taxonomy.json"),
                MilestoneRoadmapPath = null,
                ProjectFieldMapPath = null,
            };

            var result = await reader.ReadAsync(options, CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.NotNull(result.Value);
            Assert.Empty(result.Value!.Warnings);
            Assert.NotNull(result.Value.LabelTaxonomy);
            Assert.NotEmpty(result.Value.LabelTaxonomy!.Labels);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAsync_ParsesIssueTemplateFields_WithRequiredStatus()
    {
        var tempDir = CreateTempDir();
        try
        {
            WriteIssueTemplate(tempDir, "task.yml", MinimalIssueTemplate);
            WritePrTemplate(tempDir);
            WriteBacklogMap(tempDir, MinimalBacklogMap);

            var reader = CreateReader();
            var options = OptionsForTestData(tempDir) with
            {
                LabelTaxonomyPath = null,
                MilestoneRoadmapPath = null,
                ProjectFieldMapPath = null,
            };

            var result = await reader.ReadAsync(options, CancellationToken.None);

            Assert.True(result.IsSuccess);
            var template = result.Value!.IssueTemplates.FirstOrDefault(t => t.FileName == "task.yml");
            Assert.NotNull(template);
            Assert.Equal("Task", template!.Name);
            Assert.Contains(template.DefaultLabels, l => l == "type:task");

            var parentField = template.Fields.FirstOrDefault(f => f.Id == "parent");
            Assert.NotNull(parentField);
            Assert.True(parentField!.Required);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private static FlowOSLocalRulesReader CreateReader() =>
        new(new FlowOSBacklogMapReader(), new FlowOSLabelTaxonomyReader(),
            new FlowOSMilestoneRoadmapReader(), new FlowOSProjectFieldMapReader());

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "flowos-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, ".github", "ISSUE_TEMPLATE"));
        return dir;
    }

    private static void WriteIssueTemplate(string tempDir, string fileName, string content)
        => File.WriteAllText(Path.Combine(tempDir, ".github", "ISSUE_TEMPLATE", fileName), content);

    private static void WritePrTemplate(string tempDir)
        => File.WriteAllText(Path.Combine(tempDir, ".github", "pull_request_template.md"), "## Summary\n\n## Related Issues\n");

    private static void WriteBacklogMap(string tempDir, string content)
        => File.WriteAllText(Path.Combine(tempDir, "backlog-map.flowos.json"), content);
}
