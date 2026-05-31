using System.Text.Json;

namespace FlowOS.Tools.GitHub.Models;

public sealed record LabelTaxonomy(IReadOnlyDictionary<string, IReadOnlyList<GitHubLabelInfo>> Categories)
{
    public static async Task<LabelTaxonomy> LoadAsync(string path, CancellationToken cancellationToken)
    {
        var text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        var document = JsonDocument.Parse(text);
        var categories = new Dictionary<string, IReadOnlyList<GitHubLabelInfo>>(StringComparer.OrdinalIgnoreCase);

        foreach (var property in document.RootElement.EnumerateObject())
        {
            var labels = property.Value.EnumerateArray()
                .Select(node => new GitHubLabelInfo(
                    node.GetProperty("name").GetString() ?? string.Empty,
                    node.GetProperty("color").GetString() ?? string.Empty,
                    node.TryGetProperty("description", out var desc) ? desc.GetString() : null,
                    null))
                .ToArray();
            categories[property.Name] = labels;
        }

        return new LabelTaxonomy(categories);
    }
}
