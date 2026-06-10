using System.Text;
using FlowOS.Tools.GitHub.Cli.Commands;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Cli;

[Collection("ConsoleCapture")]
public sealed class StateExportCommandTests
{
    [Fact]
    public async Task ExecuteAsync_WritesStateFileWithSnapshotSectionCounts()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "flowos-state-export-test-" + Guid.NewGuid().ToString("N"));
        var outPath = Path.Combine(tempDir, "github-state.json");
        Directory.CreateDirectory(tempDir);

        try
        {
            var graphQl = new FakeGraphQlClient();
            graphQl.SetupQuery("OpenIssues", "{\"repository\":{\"issues\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[{\"id\":\"issue-id\",\"number\":1,\"title\":\"Test issue\",\"body\":\"\",\"state\":\"OPEN\",\"milestone\":null,\"labels\":{\"nodes\":[{\"name\":\"type:task\"}]},\"projectItems\":{\"nodes\":[{\"id\":\"item-1\"}]}}]}}}");
            graphQl.SetupQuery("OpenIssueRelations", "{\"repository\":{\"issues\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[{\"number\":1,\"parent\":null,\"subIssues\":{\"nodes\":[]}}]}}}");
            graphQl.SetupQuery("ProjectV2ByTitle", "{\"user\":{\"projectsV2\":{\"nodes\":[{\"id\":\"project-1\",\"title\":\"Test Project\"}]}},\"organization\":null}");
            graphQl.SetupQuery("ProjectItemsWithFieldValues", "{\"node\":{\"items\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[{\"id\":\"item-1\",\"content\":{\"__typename\":\"Issue\",\"number\":1,\"title\":\"Test issue\",\"state\":\"OPEN\",\"body\":\"\",\"labels\":{\"nodes\":[]},\"milestone\":null},\"fieldValues\":{\"nodes\":[]}}]}}}");
            graphQl.SetupQuery("OpenPullRequests", "{\"repository\":{\"pullRequests\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[{\"id\":\"pr-id\",\"number\":3,\"title\":\"PR\",\"body\":\"Closes #1\",\"state\":\"OPEN\",\"milestone\":null,\"labels\":{\"nodes\":[]},\"projectItems\":{\"nodes\":[]},\"closingIssuesReferences\":{\"nodes\":[{\"number\":1,\"title\":\"Test issue\"}]}}]}}}");
            graphQl.SetupQuery("Labels", "{\"repository\":{\"labels\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[{\"name\":\"type:task\",\"color\":\"ffffff\",\"description\":\"desc\",\"id\":\"lbl-1\"}]}}}");
            graphQl.SetupQuery("Milestones", "{\"repository\":{\"milestones\":{\"nodes\":[{\"title\":\"Alpha\",\"description\":null,\"state\":\"open\",\"dueOn\":null,\"id\":\"ms-1\"}]}}}");

            var labelService = new GitHubLabelService(graphQl, new FakeRestClient());
            var milestoneService = new GitHubMilestoneService(graphQl);
            var operation = new ExportGitHubStateOperation(graphQl, labelService, milestoneService);

            var services = new ServiceCollection();
            services.AddSingleton(new FlowOSGitHubConfig
            {
                Repository = new RepositoryConfig { Owner = "org", Name = "repo" },
                Project = new ProjectConfig { Title = "Test Project" },
                Paths = new PathsConfig { StateOutput = outPath },
            });
            services.AddSingleton(operation);
            var provider = services.BuildServiceProvider();

            var originalOut = Console.Out;
            await using var writer = new StringWriter();
            Console.SetOut(writer);

            try
            {
                var result = await StateExportCommand.ExecuteAsync(provider, Array.Empty<string>());

                var output = writer.ToString();
                Assert.Equal(0, result);
                Assert.DoesNotContain("[WARN]", output);
                Assert.Contains("Project items: 1", output);
                Assert.Contains("Pull requests: 1", output);
                Assert.True(File.Exists(outPath));

                var savedJson = File.ReadAllText(outPath, Encoding.UTF8);
                Assert.Contains("\"owner\": \"org\"", savedJson);
                Assert.Contains("\"repository\": \"repo\"", savedJson);
                Assert.Contains("\"projectItems\": [", savedJson);
                Assert.Contains("\"pullRequests\": [", savedJson);
                Assert.Contains("\"warnings\": []", savedJson);
            }
            finally
            {
                Console.SetOut(originalOut);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
