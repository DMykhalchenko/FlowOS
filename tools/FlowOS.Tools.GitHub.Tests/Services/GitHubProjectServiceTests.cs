using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Services;

public sealed class GitHubProjectServiceTests
{
    private static string ProjectItemDetailsJson(string projectId = "proj-1", string fieldId = "field-1", string dataType = "TEXT", string fieldName = "Status")
        => $@"{{
  ""node"": {{
    ""id"": ""item-1"",
    ""project"": {{
      ""id"": ""{projectId}"",
      ""fields"": {{
        ""nodes"": [
          {{""id"":""{fieldId}"",""name"":""{fieldName}"",""dataType"":""{dataType}""}}
        ]
      }}
    }}
  }}
}}";

    private static string ProjectItemDetailsJsonSingleSelect(string optionId = "opt-1", string optionName = "In Progress")
        => $@"{{
  ""node"": {{
    ""id"": ""item-1"",
    ""project"": {{
      ""id"": ""proj-1"",
      ""fields"": {{
        ""nodes"": [
          {{
            ""id"": ""field-1"",
            ""name"": ""Status"",
            ""dataType"": ""SINGLE_SELECT"",
            ""options"": [
              {{""id"":""{optionId}"",""name"":""{optionName}""}}
            ]
          }}
        ]
      }}
    }}
  }}
}}";

    private static string UpdateFieldValueJson()
        => @"{""updateProjectV2ItemFieldValue"":{""projectItem"":{""id"":""item-1""}}}";

    [Fact]
    public async Task SetProjectFieldValueAsync_UsesProjectItemDetailsOperationName()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectItemDetails", ProjectItemDetailsJson());
        graphQl.SetupMutation("UpdateProjectFieldValue", UpdateFieldValueJson());
        var service = BuildService(graphQl);

        var result = await service.SetProjectFieldValueAsync("item-1", "Status", "some value", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(graphQl.QueryCalls, c => c.OperationName == "ProjectItemDetails");
    }

    [Fact]
    public async Task SetProjectFieldValueAsync_SetsTextField_WhenDataTypeIsText()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectItemDetails", ProjectItemDetailsJson(dataType: "TEXT", fieldName: "Notes"));
        graphQl.SetupMutation("UpdateProjectFieldValue", UpdateFieldValueJson());
        var service = BuildService(graphQl);

        var result = await service.SetProjectFieldValueAsync("item-1", "Notes", "hello", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(graphQl.MutationCalls, c => c.OperationName == "UpdateProjectFieldValue");
    }

    [Fact]
    public async Task SetProjectFieldValueAsync_ResolvesOptionId_WhenDataTypeIsSingleSelect()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectItemDetails", ProjectItemDetailsJsonSingleSelect(optionId: "opt-99", optionName: "In Progress"));
        graphQl.SetupMutation("UpdateProjectFieldValue", UpdateFieldValueJson());
        var service = BuildService(graphQl);

        var result = await service.SetProjectFieldValueAsync("item-1", "Status", "In Progress", CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task SetProjectFieldValueAsync_ReturnsFailure_WhenOptionNotFound()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectItemDetails", ProjectItemDetailsJsonSingleSelect(optionName: "Done"));
        var service = BuildService(graphQl);

        var result = await service.SetProjectFieldValueAsync("item-1", "Status", "NonExistentOption", CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("NonExistentOption", result.Errors[0]);
    }

    [Fact]
    public async Task SetProjectFieldValueAsync_ReturnsFailure_ForUnsupportedFieldType()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectItemDetails", ProjectItemDetailsJson(dataType: "MILESTONE", fieldName: "Milestone"));
        var service = BuildService(graphQl);

        var result = await service.SetProjectFieldValueAsync("item-1", "Milestone", "v1.0", CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("Unsupported field type", result.Errors[0]);
    }

    [Fact]
    public async Task SetProjectFieldValueAsync_ReturnsFailure_WhenProjectItemIdIsEmpty()
    {
        var graphQl = new FakeGraphQlClient();
        var service = BuildService(graphQl);

        var result = await service.SetProjectFieldValueAsync("", "Status", "val", CancellationToken.None);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task ListIssueProjectItemsAsync_ParsesIssueItemsAndSkipsEmptyFieldNodes()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectItemsWithFieldValues", @"{
  ""node"": {
    ""items"": {
      ""pageInfo"": { ""hasNextPage"": false, ""endCursor"": null },
      ""nodes"": [
        {
          ""id"": ""PVTI_1"",
          ""content"": {
            ""__typename"": ""Issue"",
            ""number"": 42,
            ""title"": ""Issue"",
            ""state"": ""OPEN"",
            ""body"": ""Body"",
            ""labels"": { ""nodes"": [] },
            ""milestone"": null
          },
          ""fieldValues"": {
            ""nodes"": [
              {},
              { ""field"": { ""name"": ""Status"" }, ""name"": ""Backlog"" },
              { ""field"": { ""name"": ""Trace IDs"" }, ""text"": ""TRC-001"" }
            ]
          }
        },
        {
          ""id"": ""PVTI_2"",
          ""content"": {
            ""__typename"": ""PullRequest"",
            ""number"": 7,
            ""title"": ""PR"",
            ""state"": ""OPEN"",
            ""body"": ""Body"",
            ""labels"": { ""nodes"": [] },
            ""milestone"": null
          },
          ""fieldValues"": { ""nodes"": [] }
        }
      ]
    }
  }
}");
        var service = BuildService(graphQl);

        var result = await service.ListIssueProjectItemsAsync(
            new GitHubProjectRef("org", "FlowOS Roadmap", new GitHubNodeId("PVT_1")),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value!);
        Assert.Equal(42, item.IssueNumber);
        Assert.Equal("PVTI_1", item.ProjectItem.ItemId);
        Assert.Equal("Backlog", item.ProjectItem.FieldValues["Status"]);
        Assert.Equal("TRC-001", item.ProjectItem.FieldValues["Trace IDs"]);
    }

    [Fact]
    public async Task AddItemToProjectAsync_SurfacesTokenScopeGuidance_WhenContentNodeCannotBeResolved()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("ProjectV2ByTitle", @"{""user"":{""projectsV2"":{""nodes"":[{""id"":""PVT_1"",""title"":""FlowOS Roadmap""}]}}}");
        graphQl.SetupMutation("AddProjectItem", _ => FakeGraphQlClient.ErrorResponse(
            "Could not resolve to a node with the global id of 'I_abc123'."));
        var service = BuildService(graphQl);

        var project = new GitHubProjectRef("owner", "FlowOS Roadmap", new GitHubNodeId("PVT_1"));
        var result = await service.AddItemToProjectAsync(project, new GitHubNodeId("I_abc123"), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Errors, e => e.Contains("repo") && e.Contains("scope"));
    }

    private static GitHubProjectService BuildService(FakeGraphQlClient graphQl)
    {
        var rest = new FakeRestClient();
        var nodeIdResolver = new GitHubNodeIdResolver(graphQl, rest);
        return new GitHubProjectService(graphQl, nodeIdResolver);
    }
}
