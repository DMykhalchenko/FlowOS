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

public sealed class StateExportCommandTests
{
    [Fact]
    public async Task ExecuteAsync_EmitsWarningsAndWritesStateFile()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "flowos-state-export-test-" + Guid.NewGuid().ToString("N"));
        var outPath = Path.Combine(tempDir, "github-state.json");
        Directory.CreateDirectory(tempDir);

        try
        {
            var graphQl = new FakeGraphQlClient();
                graphQl.SetupQuery("OpenIssues", "{\"repository\":{\"issues\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[{\"id\":\"issue-id\",\"number\":1,\"title\":\"Test issue\",\"state\":\"OPEN\",\"milestone\":null,\"labels\":{\"nodes\":[{\"name\":\"type:task\"}]},\"projectItems\":{\"nodes\":[]}}]}}}");
            graphQl.SetupQuery("Labels", "{\"repository\":{\"labels\":{\"nodes\":[{\"name\":\"type:task\",\"color\":\"ffffff\",\"description\":\"desc\",\"id\":\"lbl-1\"}]}}}");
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
                Assert.Contains("[WARN]", output);
                Assert.Contains("Project item snapshots are not exported", output);
                Assert.Contains("Pull request snapshots are not exported", output);
                Assert.Contains("Native sub-issue relation snapshots are not exported", output);
                Assert.True(File.Exists(outPath));

                var savedJson = File.ReadAllText(outPath, Encoding.UTF8);
                Assert.Contains("\"owner\": \"org\"", savedJson);
                Assert.Contains("\"repository\": \"repo\"", savedJson);
                Assert.Contains("\"warnings\": [", savedJson);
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
