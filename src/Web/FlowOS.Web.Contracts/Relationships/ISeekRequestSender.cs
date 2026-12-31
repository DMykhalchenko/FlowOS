// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Relationships;

/// <summary>The one write of the form inside the app, a request to all teachers (#13062). The web's public form has more: a space's and a teacher's link.</summary>
public interface ISeekRequestSender
{
    /// <summary>Sends it and returns its id; a refusal is an <see cref="InvalidOperationException"/> with the domain's code.</summary>
    Task<Guid> SendAsync(PlatformActorId student, SeekRequestDraft draft, CancellationToken cancellationToken);
}
