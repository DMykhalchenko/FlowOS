// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Releases;

// The record that a release window's changelog has been published (#6976). Platform-global: a release belongs
// to the platform itself, not to any studio or person (IPlatformGlobal, DEC-075), and carries no actor.
//
// It is the transactional trigger the file-based changelog lacks: a repo file raises no domain event, so this
// row — persisted by the app when it finds a window in the deployed image that it has not published yet — is
// what makes ReleaseNotePublished exist iff the publication committed (the outbox contract).
//
// WindowId is unique, so a second instance or a restart cannot publish a window twice. A BASELINE publication
// (announce: false) records a window without raising the event: the first run after this ships finds every
// existing window "new", and announcing them would notify everyone about weeks that are history.
public sealed partial class ReleasePublication : IHasDomainEvents, IPlatformGlobal
{
    private readonly List<object> _domainEvents = [];

    public ReleasePublicationId Id { get; private set; }
    public string WindowId { get; private set; } = string.Empty;
    public bool Announced { get; private set; }
    public DateTimeOffset PublishedAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private ReleasePublication() { }

    [GeneratedRegex(@"^\d{4}-W\d{2}$")]
    private static partial Regex WindowIdShape();

    public static ReleasePublication Publish(
        string windowId,
        IReadOnlyList<string> audiences,
        IReadOnlyList<int> issueNumbers,
        bool announce,
        DateTimeOffset now)
    {
        if (!WindowIdShape().IsMatch(windowId))
            throw new InvalidOperationException("release.window_invalid");
        if (audiences.Any(a => !ReleaseAudiences.IsKnown(a)))
            throw new InvalidOperationException("release.audience_unknown");
        if (issueNumbers.Any(n => n <= 0))
            throw new InvalidOperationException("release.issue_number_invalid");

        var publication = new ReleasePublication
        {
            Id = ReleasePublicationId.New(),
            WindowId = windowId,
            Announced = announce,
            PublishedAtUtc = now,
        };

        if (announce)
        {
            publication._domainEvents.Add(new ReleaseNotePublished(
                publication.Id,
                windowId,
                [.. audiences.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
                [.. issueNumbers.Distinct().Order()],
                now));
        }

        return publication;
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
