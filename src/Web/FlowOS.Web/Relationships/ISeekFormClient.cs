// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Relationships;

/// <summary>The «Шукаю» form's reads and its one write (#12147 layer 3, D52-X63). Every call resolves its stores in a scope of its own (ADR-0014).</summary>
internal interface ISeekFormClient
{
    Task<SeekFormTarget?> FindSpaceAsync(string slug, CancellationToken cancellationToken);

    Task<SeekFormTarget?> FindTeacherAsync(string slug, CancellationToken cancellationToken);

    /// <summary>The general form: no space, no teacher, the five chips of board SeekFormGeneral.</summary>
    SeekFormTarget General();

    /// <summary>Sends the request through <c>SeekSessionHandler</c> (a duplicate is merged, the sixth live request refused); returns its id.</summary>
    Task<Guid> SendAsync(PlatformActorId student, SeekFormTarget target, SeekFormState state, CancellationToken cancellationToken);

    /// <summary>The student's own request, or null — another person's id reads exactly like one that does not exist.</summary>
    Task<SeekRequestSent?> GetSentAsync(PlatformActorId student, Guid requestId, SeekFormTarget target, CancellationToken cancellationToken);
}
