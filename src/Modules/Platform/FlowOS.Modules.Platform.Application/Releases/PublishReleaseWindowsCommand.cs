// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Releases;

namespace FlowOS.Modules.Platform.Application.Releases;

/// <summary>One changelog window as found in the deployed image.</summary>
public sealed record ReleaseWindow(string WindowId, IReadOnlyList<string> Audiences, IReadOnlyList<int> IssueNumbers);

/// <summary>
/// Publishes every window the app has not published yet (#6976). Idempotent: running it again with the same
/// windows does nothing. The FIRST run on a database with no publications at all records every window it finds
/// as a silent baseline — otherwise the deploy that ships this would announce every historical week.
/// </summary>
public sealed record PublishReleaseWindowsCommand(IReadOnlyList<ReleaseWindow> Windows);

public sealed class PublishReleaseWindowsHandler
{
    private readonly IReleasePublicationRepository _repository;

    public PublishReleaseWindowsHandler(IReleasePublicationRepository repository) => _repository = repository;

    /// <returns>The window ids announced by this call (empty for a baseline or a no-op).</returns>
    public async Task<IReadOnlyList<string>> HandleAsync(
        PublishReleaseWindowsCommand command, CancellationToken cancellationToken)
    {
        var published = await _repository.GetPublishedWindowIdsAsync(cancellationToken).ConfigureAwait(false);
        var baseline = published.Count == 0;

        var announced = new List<string>();
        var added = false;

        // Oldest first, so announcements reach the outbox in the order the windows happened.
        foreach (var window in command.Windows
                     .DistinctBy(w => w.WindowId, StringComparer.Ordinal)
                     .Where(w => !published.Contains(w.WindowId))
                     .OrderBy(w => w.WindowId, StringComparer.Ordinal))
        {
            var publication = ReleasePublication.Publish(
                window.WindowId, window.Audiences, window.IssueNumbers, announce: !baseline, DateTimeOffset.UtcNow);
            await _repository.AddAsync(publication, cancellationToken).ConfigureAwait(false);
            added = true;
            if (!baseline)
                announced.Add(window.WindowId);
        }

        if (added)
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return announced;
    }
}
