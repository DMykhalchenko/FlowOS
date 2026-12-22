// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Queries;

namespace FlowOS.Web.Messenger;

// Meta v2 L1 (#10243) — a teacher's confirmed Instagram, for the «Викладання» → «Instagram» sheet and the «Зв'язок» of /p/{slug}.
public interface IPractitionerInstagramClient
{
    /// <summary>The confirmed account, or null when the person has none connected.</summary>
    Task<PractitionerInstagramView?> GetAsync(Guid actorId, CancellationToken cancellationToken);

    /// <summary>False when there was nothing to disconnect.</summary>
    Task<bool> DisconnectAsync(Guid actorId, CancellationToken cancellationToken);
}
