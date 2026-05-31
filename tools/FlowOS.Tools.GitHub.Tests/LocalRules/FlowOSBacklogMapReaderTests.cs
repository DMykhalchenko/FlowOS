using FlowOS.Tools.GitHub.LocalRules;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.LocalRules;

public sealed class FlowOSBacklogMapReaderTests
{
    private const string ValidBacklogMap = @"{
  ""Generated"": ""2026-05-31"",
  ""Repository"": ""DMykhalchenko/FlowOS"",
  ""Groups"": [
    {
      ""Name"": ""M0 Quality Gates"",
      ""Description"": ""Core M0 backlog hierarchy."",
      ""RecommendedMilestone"": ""M0 - Foundation & Pre-MVP Setup"",
      ""RecommendedWorkType"": ""Process/Automation"",
      ""Relations"": [
        { ""Parent"": 37, ""Children"": [38, 39], ""Notes"": ""Root issues."" }
      ]
    }
  ],
  ""OpenDecisions"": [
    { ""Issue"": 99, ""Notes"": ""Overlaps with #68."" }
  ]
}";

    [Fact]
    public async Task ReadAsync_ParsesGroupsAndRelations()
    {
        var file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, ValidBacklogMap);
            var reader = new FlowOSBacklogMapReader();

            var result = await reader.ReadAsync(file, CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Single(result.Value!.Groups);
            Assert.Equal("M0 Quality Gates", result.Value.Groups[0].Name);
            Assert.Single(result.Value.Groups[0].Relations);
            Assert.Equal(37, result.Value.Groups[0].Relations[0].Parent);
            Assert.Equal(new[] { 38, 39 }, result.Value.Groups[0].Relations[0].Children);
            Assert.Single(result.Value.OpenDecisions);
            Assert.Equal(99, result.Value.OpenDecisions[0].Issue);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task ReadAsync_ReturnsFailure_WhenFileNotFound()
    {
        var reader = new FlowOSBacklogMapReader();

        var result = await reader.ReadAsync("/nonexistent/path.json", CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.NotEmpty(result.Errors);
    }
}
