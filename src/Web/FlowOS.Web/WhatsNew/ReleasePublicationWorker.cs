// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Releases;

namespace FlowOS.Web.WhatsNew;

// #6976 — publishes the changelog windows found in the deployed image (docs/process/project-management/changelog.md:
// "published = the file is in main AND in the deployed image"). A repo file raises no domain event, so the app
// itself notices a window it has not published yet and persists a ReleasePublication, which raises
// ReleaseNotePublished through the outbox. No CLI-to-app channel is needed.
//
// Runs shortly after start and retries a few times: it must not delay the host's startup, and a transient
// database error at boot must not leave a window unpublished until the next deploy. Idempotent by design, so a
// restart or a second instance is harmless (WindowId is unique).
internal sealed class ReleasePublicationWorker(
    IServiceScopeFactory scopeFactory,
    IChangelogSource changelog,
    ILogger<ReleasePublicationWorker> logger) : BackgroundService
{
    internal static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(20);
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(5);
    internal const int MaxAttempts = 5;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartupDelay, stoppingToken).ConfigureAwait(false);

            for (var attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                if (await TryPublishAsync(attempt, stoppingToken).ConfigureAwait(false))
                    return;

                await Task.Delay(RetryDelay, stoppingToken).ConfigureAwait(false);
            }

            logger.LogError("Release windows were not published after {Attempts} attempts; they publish on the next start.", MaxAttempts);
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }

    internal async Task<bool> TryPublishAsync(int attempt, CancellationToken cancellationToken)
    {
        try
        {
            var result = changelog.Load();
            foreach (var failed in result.FailedWindows)
                logger.LogWarning("Changelog window {Window} could not be read and was not published.", failed);

            await using var scope = scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<PublishReleaseWindowsHandler>();
            var announced = await handler
                .HandleAsync(new PublishReleaseWindowsCommand([.. result.Releases.Select(ReleaseWindowMapper.ToReleaseWindow)]), cancellationToken)
                .ConfigureAwait(false);

            if (announced.Count > 0)
                logger.LogInformation("Published release windows {Windows}.", string.Join(", ", announced));
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Publishing release windows failed on attempt {Attempt} of {Max}.", attempt, MaxAttempts);
            return false;
        }
    }
}
