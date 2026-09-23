// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// The CRM <c>linked_actor_id</c> resolution hop (docs/ui/pages/platform/users/spec.md → *The emptiness
/// indicator*, "Client-scoped modules go through CRM"): <c>client_id</c> in CRM, Booking, Attendance,
/// Memberships, Gamification, LearningPaths and Shop is a module-local client id, not an actor id. A
/// client-scoped <see cref="IEmptinessProbe"/> resolves the person's CRM client ids through this contract
/// first — one person may be a client of several studios, so more than one id can come back — then checks
/// its own table for any of them. The contract lives here, in the shared kernel, so a client-scoped
/// module's probe can depend on it without referencing CRM's assembly (Architecture Rules → module
/// boundaries); <c>FlowOS.Modules.CRM.Infrastructure</c> is the only implementation, registered in that
/// module's own DI extension.
/// </summary>
public interface ICrmLinkedClientIdsResolver
{
    /// <summary>
    /// Every CRM <c>ClientId</c> (across every tenant) whose <c>linked_actor_id</c> equals
    /// <paramref name="actorId"/>. An empty result means "resolution found no linked client for this
    /// actor" — a caller must **not** read that as "so the client-scoped probe is zero" (docs/ui/pages/platform/users/spec.md
    /// and <see cref="ProbeAnswer.Unknown"/>'s own doc comment: "a client-scoped probe with no linked CRM
    /// client" is an Unknown case, not a Zero one).
    /// </summary>
    Task<IReadOnlyCollection<Guid>> ResolveAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
