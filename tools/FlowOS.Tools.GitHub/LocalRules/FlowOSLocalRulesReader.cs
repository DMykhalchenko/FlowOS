using System.Text.Json;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Defaults;
using FlowOS.Tools.GitHub.LocalRules.Models;

namespace FlowOS.Tools.GitHub.LocalRules;

public sealed class FlowOSLocalRulesReader : IFlowOSLocalRulesReader
{
    private readonly IFlowOSBacklogMapReader _backlogMapReader;
    private readonly IFlowOSLabelTaxonomyReader _labelTaxonomyReader;
    private readonly IFlowOSMilestoneRoadmapReader _milestoneRoadmapReader;
    private readonly IFlowOSProjectFieldMapReader _projectFieldMapReader;

    public FlowOSLocalRulesReader(
        IFlowOSBacklogMapReader backlogMapReader,
        IFlowOSLabelTaxonomyReader labelTaxonomyReader,
        IFlowOSMilestoneRoadmapReader milestoneRoadmapReader,
        IFlowOSProjectFieldMapReader projectFieldMapReader)
    {
        _backlogMapReader = backlogMapReader;
        _labelTaxonomyReader = labelTaxonomyReader;
        _milestoneRoadmapReader = milestoneRoadmapReader;
        _projectFieldMapReader = projectFieldMapReader;
    }

    public async Task<Result<FlowOSLocalRulesSource>> ReadAsync(LocalRulesReaderOptions options, CancellationToken cancellationToken)
    {
        var warnings = new List<string>();
        var errors = new List<string>();

        var issueTemplates = await ReadIssueTemplatesAsync(options.IssueTemplatesDirectory, warnings, errors, cancellationToken).ConfigureAwait(false);
        var prTemplate = await ReadPullRequestTemplateAsync(options.PullRequestTemplatePath, warnings, errors, cancellationToken).ConfigureAwait(false);
        var backlogMap = await ReadBacklogMapAsync(options.BacklogMapPath, warnings, errors, required: true, cancellationToken).ConfigureAwait(false);
        var labelTaxonomy = options.LabelTaxonomyPath is not null && File.Exists(options.LabelTaxonomyPath)
            ? await ReadLabelTaxonomyAsync(options.LabelTaxonomyPath, warnings, errors, required: false, cancellationToken).ConfigureAwait(false)
            : FlowOSLabelTaxonomyDefaults.Build();
        var milestoneRoadmap = options.MilestoneRoadmapPath is not null && File.Exists(options.MilestoneRoadmapPath)
            ? await ReadMilestoneRoadmapAsync(options.MilestoneRoadmapPath, warnings, errors, required: false, cancellationToken).ConfigureAwait(false)
            : FlowOSMilestoneDefaults.Build();
        var projectFieldMap = options.ProjectFieldMapPath is not null && File.Exists(options.ProjectFieldMapPath)
            ? await ReadProjectFieldMapAsync(options.ProjectFieldMapPath, warnings, errors, required: false, cancellationToken).ConfigureAwait(false)
            : FlowOSProjectFieldDefaults.Build();

        var source = new FlowOSLocalRulesSource
        {
            IssueTemplates = issueTemplates,
            PullRequestTemplate = prTemplate,
            BacklogMap = backlogMap,
            LabelTaxonomy = labelTaxonomy,
            MilestoneRoadmap = milestoneRoadmap,
            ProjectFieldMap = projectFieldMap,
            Warnings = warnings,
            Errors = errors,
        };

        return errors.Count > 0
            ? Result<FlowOSLocalRulesSource>.Failure(errors)
            : Result<FlowOSLocalRulesSource>.Success(source);
    }

    private static async Task<IReadOnlyList<FlowOSIssueTemplateDefinition>> ReadIssueTemplatesAsync(
        string directory, List<string> warnings, List<string> errors, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(directory))
        {
            errors.Add($"Issue templates directory not found: {directory}");
            return Array.Empty<FlowOSIssueTemplateDefinition>();
        }

        var files = Directory.GetFiles(directory, "*.yml");
        if (files.Length == 0)
        {
            warnings.Add($"No issue template YAML files found in: {directory}");
            return Array.Empty<FlowOSIssueTemplateDefinition>();
        }

        var templates = new List<FlowOSIssueTemplateDefinition>();
        foreach (var file in files.OrderBy(f => f))
        {
            try
            {
                var text = await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false);
                var template = ParseIssueTemplate(Path.GetFileName(file), text);
                if (template is not null)
                {
                    templates.Add(template);
                }
            }
            catch (Exception ex)
            {
                warnings.Add($"Could not parse issue template {file}: {ex.Message}");
            }
        }

        return templates;
    }

    private static FlowOSIssueTemplateDefinition? ParseIssueTemplate(string fileName, string yaml)
    {
        var lines = yaml.Split('\n');
        var name = ExtractYamlScalar(lines, "name:");
        var description = ExtractYamlScalar(lines, "description:");
        var labelsLine = ExtractYamlScalar(lines, "labels:");
        var defaultLabels = ParseInlineArray(labelsLine);
        var fields = ParseIssueTemplateFields(yaml);

        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return new FlowOSIssueTemplateDefinition
        {
            FileName = fileName,
            Name = name,
            Description = description ?? string.Empty,
            DefaultLabels = defaultLabels,
            Fields = fields,
        };
    }

    private static string? ExtractYamlScalar(string[] lines, string key)
    {
        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith(key, StringComparison.OrdinalIgnoreCase))
            {
                return trimmed.Substring(key.Length).Trim().Trim('"', '\'');
            }
        }

        return null;
    }

    private static IReadOnlyList<string> ParseInlineArray(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Array.Empty<string>();
        }

        var trimmed = value.Trim('[', ']');
        return trimmed.Split(',')
            .Select(s => s.Trim().Trim('"', '\''))
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToArray();
    }

    private static IReadOnlyList<FlowOSIssueTemplateFieldDefinition> ParseIssueTemplateFields(string yaml)
    {
        var fields = new List<FlowOSIssueTemplateFieldDefinition>();
        var lines = yaml.Split('\n');

        string? currentId = null;
        string? currentLabel = null;
        string? currentType = null;
        bool currentRequired = false;
        bool inValidations = false;
        bool inAttributes = false;

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var trimmed = line.TrimStart();
            var indent = line.Length - trimmed.Length;

            if (indent == 2 && trimmed.StartsWith("- type:", StringComparison.OrdinalIgnoreCase))
            {
                if (currentId is not null && currentType is not null)
                {
                    fields.Add(new FlowOSIssueTemplateFieldDefinition
                    {
                        Id = currentId,
                        Label = currentLabel ?? currentId,
                        FieldType = currentType,
                        Required = currentRequired,
                    });
                }

                currentId = null;
                currentLabel = null;
                currentType = trimmed.Substring("- type:".Length).Trim();
                currentRequired = false;
                inValidations = false;
                inAttributes = false;
            }
            else if (indent == 4 && trimmed.StartsWith("id:", StringComparison.OrdinalIgnoreCase))
            {
                currentId = trimmed.Substring("id:".Length).Trim();
            }
            else if (indent == 4 && trimmed.StartsWith("attributes:", StringComparison.OrdinalIgnoreCase))
            {
                inAttributes = true;
                inValidations = false;
            }
            else if (indent == 4 && trimmed.StartsWith("validations:", StringComparison.OrdinalIgnoreCase))
            {
                inValidations = true;
                inAttributes = false;
            }
            else if (inAttributes && indent == 6 && trimmed.StartsWith("label:", StringComparison.OrdinalIgnoreCase))
            {
                currentLabel = trimmed.Substring("label:".Length).Trim().Trim('"', '\'');
            }
            else if (inValidations && indent == 6 && trimmed.StartsWith("required:", StringComparison.OrdinalIgnoreCase))
            {
                currentRequired = trimmed.Substring("required:".Length).Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
            }
        }

        if (currentId is not null && currentType is not null)
        {
            fields.Add(new FlowOSIssueTemplateFieldDefinition
            {
                Id = currentId,
                Label = currentLabel ?? currentId,
                FieldType = currentType,
                Required = currentRequired,
            });
        }

        return fields;
    }

    private static async Task<FlowOSPullRequestTemplateDefinition?> ReadPullRequestTemplateAsync(
        string path, List<string> warnings, List<string> errors, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            errors.Add($"Pull request template not found: {path}");
            return null;
        }

        var content = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        var lines = content.Split('\n');
        var sections = lines
            .Where(l => l.TrimStart().StartsWith("## ", StringComparison.Ordinal))
            .Select(l => l.TrimStart().Substring(3).Trim())
            .ToArray();

        var requiredSections = sections
            .Where(section => !IsSectionOptional(content, $"## {section}"))
            .ToArray();

        return new FlowOSPullRequestTemplateDefinition
        {
            FilePath = path,
            Content = content,
            Sections = sections,
            RequiredSections = requiredSections,
        };
    }

    private static bool IsSectionOptional(string content, string sectionHeader)
    {
        var idx = content.IndexOf(sectionHeader, StringComparison.Ordinal);
        if (idx < 0) return false;
        var nextSection = content.IndexOf("\n## ", idx + 1, StringComparison.Ordinal);
        var sectionBody = nextSection < 0
            ? content.Substring(idx)
            : content.Substring(idx, nextSection - idx);
        return sectionBody.Contains("<!-- Optional", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<FlowOSBacklogMap?> ReadBacklogMapAsync(
        string path, List<string> warnings, List<string> errors, bool required, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            (required ? errors : warnings).Add(required
                ? $"Required file not found: {path}"
                : $"Optional configuration file not found: {path}");
            return null;
        }

        var result = await _backlogMapReader.ReadAsync(path, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            (required ? errors : warnings).AddRange(result.Errors);
            return null;
        }

        return result.Value;
    }

    private async Task<FlowOSLabelTaxonomy?> ReadLabelTaxonomyAsync(
        string path, List<string> warnings, List<string> errors, bool required, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            (required ? errors : warnings).Add(required
                ? $"Required file not found: {path}"
                : $"Optional configuration file not found: {path}");
            return null;
        }

        var result = await _labelTaxonomyReader.ReadAsync(path, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            (required ? errors : warnings).AddRange(result.Errors);
            return null;
        }

        return result.Value;
    }

    private async Task<FlowOSMilestoneRoadmap?> ReadMilestoneRoadmapAsync(
        string path, List<string> warnings, List<string> errors, bool required, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            (required ? errors : warnings).Add(required
                ? $"Required file not found: {path}"
                : $"Optional configuration file not found: {path}");
            return null;
        }

        var result = await _milestoneRoadmapReader.ReadAsync(path, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            (required ? errors : warnings).AddRange(result.Errors);
            return null;
        }

        return result.Value;
    }

    private async Task<FlowOSProjectFieldMap?> ReadProjectFieldMapAsync(
        string path, List<string> warnings, List<string> errors, bool required, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            (required ? errors : warnings).Add(required
                ? $"Required file not found: {path}"
                : $"Optional configuration file not found: {path}");
            return null;
        }

        var result = await _projectFieldMapReader.ReadAsync(path, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            (required ? errors : warnings).AddRange(result.Errors);
            return null;
        }

        return result.Value;
    }
}

public sealed class FlowOSBacklogMapReader : IFlowOSBacklogMapReader
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public async Task<Result<FlowOSBacklogMap>> ReadAsync(string filePath, CancellationToken cancellationToken)
    {
        try
        {
            var text = await File.ReadAllTextAsync(filePath, cancellationToken).ConfigureAwait(false);
            var map = JsonSerializer.Deserialize<FlowOSBacklogMap>(text, Options);
            return map is null
                ? Result<FlowOSBacklogMap>.Failure($"Failed to deserialize backlog map from: {filePath}")
                : Result<FlowOSBacklogMap>.Success(map);
        }
        catch (Exception ex)
        {
            return Result<FlowOSBacklogMap>.Failure($"Error reading backlog map {filePath}: {ex.Message}");
        }
    }
}

public sealed class FlowOSLabelTaxonomyReader : IFlowOSLabelTaxonomyReader
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public async Task<Result<FlowOSLabelTaxonomy>> ReadAsync(string filePath, CancellationToken cancellationToken)
    {
        try
        {
            var text = await File.ReadAllTextAsync(filePath, cancellationToken).ConfigureAwait(false);
            var doc = System.Text.Json.JsonDocument.Parse(text);
            var labels = new List<FlowOSLabelDefinition>();

            foreach (var category in doc.RootElement.EnumerateObject())
            {
                foreach (var item in category.Value.EnumerateArray())
                {
                    labels.Add(new FlowOSLabelDefinition
                    {
                        Name = item.GetProperty("name").GetString() ?? string.Empty,
                        Color = item.GetProperty("color").GetString() ?? string.Empty,
                        Description = item.TryGetProperty("description", out var desc) ? desc.GetString() : null,
                        Category = category.Name,
                    });
                }
            }

            return Result<FlowOSLabelTaxonomy>.Success(new FlowOSLabelTaxonomy { Labels = labels });
        }
        catch (Exception ex)
        {
            return Result<FlowOSLabelTaxonomy>.Failure($"Error reading label taxonomy {filePath}: {ex.Message}");
        }
    }
}

public sealed class FlowOSMilestoneRoadmapReader : IFlowOSMilestoneRoadmapReader
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public async Task<Result<FlowOSMilestoneRoadmap>> ReadAsync(string filePath, CancellationToken cancellationToken)
    {
        try
        {
            var text = await File.ReadAllTextAsync(filePath, cancellationToken).ConfigureAwait(false);
            var roadmap = JsonSerializer.Deserialize<FlowOSMilestoneRoadmap>(text, Options);
            return roadmap is null
                ? Result<FlowOSMilestoneRoadmap>.Failure($"Failed to deserialize milestone roadmap from: {filePath}")
                : Result<FlowOSMilestoneRoadmap>.Success(roadmap);
        }
        catch (Exception ex)
        {
            return Result<FlowOSMilestoneRoadmap>.Failure($"Error reading milestone roadmap {filePath}: {ex.Message}");
        }
    }
}

public sealed class FlowOSProjectFieldMapReader : IFlowOSProjectFieldMapReader
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public async Task<Result<FlowOSProjectFieldMap>> ReadAsync(string filePath, CancellationToken cancellationToken)
    {
        try
        {
            var text = await File.ReadAllTextAsync(filePath, cancellationToken).ConfigureAwait(false);
            var map = JsonSerializer.Deserialize<FlowOSProjectFieldMap>(text, Options);
            return map is null
                ? Result<FlowOSProjectFieldMap>.Failure($"Failed to deserialize project field map from: {filePath}")
                : Result<FlowOSProjectFieldMap>.Success(map);
        }
        catch (Exception ex)
        {
            return Result<FlowOSProjectFieldMap>.Failure($"Error reading project field map {filePath}: {ex.Message}");
        }
    }
}
