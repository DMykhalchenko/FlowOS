// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Hiding;
using FlowOS.Modules.Practitioner.Application.Hiding;

namespace FlowOS.Web.Hiding;

/// <summary>
/// #9975, DEC-139 items 3, 6 and 7 — the Practitioner module's consumer of <c>SubjectHidingChanged</c>: it feeds the module's own local projection of hidden actors, which
/// /practitioners, its search, the sitemap and the discipline rows read. It lives in the composition root because a module may not reference a sibling; the payload is declared
/// here, so Practitioner never sees Platform's types, and the level is carried as the number <c>HidingLevel</c> pins (None 0, Catalogue 1, Everywhere 2).
/// </summary>
/// <remarks>The projection ignores a version at or below the one it holds, so at-least-once redelivery and out-of-order arrival cannot hide a cleared person again.</remarks>
public sealed class SubjectHidingChangedPractitionerHandler : IHidingConsumer
{
    private readonly ApplySubjectHidingChangedHandler _apply;
    private readonly IHiddenActorProjection _projection;

    public SubjectHidingChangedPractitionerHandler(ApplySubjectHidingChangedHandler apply, IHiddenActorProjection projection)
    {
        _apply = apply;
        _projection = projection;
    }

    public string Module => "practitioner";

    public Task<bool> IsSeededAsync(CancellationToken cancellationToken) => _projection.IsSeededAsync(cancellationToken);

    public Task MarkSeededAsync(CancellationToken cancellationToken) => _projection.MarkSeededAsync(cancellationToken);

    public string EventType => typeof(SubjectHidingChanged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subject_hiding_changed_unreadable");

        await _apply.HandleAsync(new ApplySubjectHidingChangedCommand(payload.ActorId, payload.Level, payload.Version), cancellationToken).ConfigureAwait(false);
    }

    private sealed record Payload(PlatformActorId ActorId, int Level, long Version);
}
