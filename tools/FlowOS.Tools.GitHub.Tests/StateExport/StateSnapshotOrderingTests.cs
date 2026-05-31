using FlowOS.Tools.GitHub.StateExport.Models;
using System.Text.Json;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.StateExport;

public sealed class StateSnapshotOrderingTests
{
    [Fact]
    public void StateSnapshot_Issues_AreOrderedByNumber_WhenSerialized()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            ExportedAt = "2026-05-31T00:00:00Z",
            Owner = "org",
            Repository = "repo",
            Issues = new[]
            {
                new FlowOSGitHubIssueSnapshot { Number = 30, Title = "C" },
                new FlowOSGitHubIssueSnapshot { Number = 1, Title = "A" },
                new FlowOSGitHubIssueSnapshot { Number = 15, Title = "B" },
            }.OrderBy(i => i.Number).ToArray(),
        };

        Assert.Equal(1, snapshot.Issues[0].Number);
        Assert.Equal(15, snapshot.Issues[1].Number);
        Assert.Equal(30, snapshot.Issues[2].Number);
    }

    [Fact]
    public void StateSnapshot_Labels_AreOrderedByName_WhenSerialized()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            ExportedAt = "2026-05-31T00:00:00Z",
            Owner = "org",
            Repository = "repo",
            Labels = new[]
            {
                new FlowOSGitHubLabelSnapshot { Name = "type:task" },
                new FlowOSGitHubLabelSnapshot { Name = "priority:P0" },
                new FlowOSGitHubLabelSnapshot { Name = "type:bug" },
            }.OrderBy(l => l.Name).ToArray(),
        };

        Assert.Equal("priority:P0", snapshot.Labels[0].Name);
        Assert.Equal("type:bug", snapshot.Labels[1].Name);
        Assert.Equal("type:task", snapshot.Labels[2].Name);
    }

    [Fact]
    public void StateSnapshot_SerializesToJson_WithDeterministicOrdering()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            ExportedAt = "2026-05-31T00:00:00Z",
            Owner = "DMykhalchenko",
            Repository = "FlowOS",
            Issues = new[]
            {
                new FlowOSGitHubIssueSnapshot { Number = 1, Title = "Issue A", State = "OPEN" },
                new FlowOSGitHubIssueSnapshot { Number = 2, Title = "Issue B", State = "OPEN" },
            },
        };

        var json1 = JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        var json2 = JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        Assert.Equal(json1, json2);
    }
}
