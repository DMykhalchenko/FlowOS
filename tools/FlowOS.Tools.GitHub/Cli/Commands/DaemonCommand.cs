using FlowOS.Tools.GitHub.Cli;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Daemon;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class DaemonCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var configDefault = provider.GetRequiredService<FlowOSGitHubConfig>().Daemon.PollIntervalSeconds;
        var pollIntervalSeconds = CommandHelper.ResolveInt(args, "--poll-interval", configDefault);
        if (pollIntervalSeconds < 10)
        {
            Console.Error.WriteLine("--poll-interval must be at least 10 seconds.");
            return 1;
        }

        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var repoToken = FlowOSGitHubProgram.ResolveRepoToken(args);
        var projectToken = FlowOSGitHubProgram.ResolveProjectToken(args) ?? repoToken;

        if (string.IsNullOrWhiteSpace(repoToken))
        {
            Console.Error.WriteLine("GitHub token is required. Set GITHUB_TOKEN, FLOWOS_GITHUB_TOKEN, or GH_TOKEN.");
            return 1;
        }

        var host = Host.CreateDefaultBuilder()
            .ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.AddSimpleConsole(o =>
                {
                    o.SingleLine = true;
                    o.TimestampFormat = "HH:mm:ss ";
                });
                logging.SetMinimumLevel(LogLevel.Information);
            })
            .ConfigureServices(services =>
            {
                DaemonServiceConfiguration.Register(services, config, repoToken!, projectToken!);
                services.AddSingleton(_ => new DaemonOptions(TimeSpan.FromSeconds(pollIntervalSeconds)));
                services.AddHostedService<GitHubEventPollingService>();
                services.AddHostedService<ScheduledReportService>();
                // ScheduledReportService is registered in a follow-up task.
                // GitHubEventPollingService and ScheduledReportService are registered in follow-up tasks.
            })
            .Build();

        var logger = host.Services.GetRequiredService<ILogger<DaemonHost>>();
        logger.LogInformation(
            "flowos-github daemon starting. Poll interval: {PollInterval}s. Repo: {Owner}/{Repo}.",
            pollIntervalSeconds,
            config.Repository.Owner,
            config.Repository.Name);

        await host.RunAsync().ConfigureAwait(false);
        return 0;
    }

    // Marker type for logger category.
    private sealed class DaemonHost;
}
