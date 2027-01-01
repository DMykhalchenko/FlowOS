// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Relationships;

/// <summary>The «Шукаю» form of a screen with no server behind it (#14038). Whose link it is comes as the kind and the slug; the general form has no slug.</summary>
public interface ISeekFormReader
{
    /// <summary>The space or the teacher of the link, or null when there is none to ask. The general form has nothing to read.</summary>
    Task<SeekFormView?> FindAsync(SeekTargetKind kind, string slug, CancellationToken cancellationToken);

    /// <summary>Sends the request and returns its id, or null when the space or the teacher is gone. A refusal is an <see cref="InvalidOperationException"/> with the domain's code.</summary>
    Task<Guid?> SendAsync(PlatformActorId student, SeekTargetKind kind, string slug, SeekRequestDraft draft, CancellationToken cancellationToken);

    /// <summary>The person's own request sent through this link, or null.</summary>
    Task<SeekRequestSent?> GetSentAsync(PlatformActorId student, SeekTargetKind kind, string slug, Guid requestId, CancellationToken cancellationToken);
}
