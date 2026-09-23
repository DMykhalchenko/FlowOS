// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// Whether an account holds a practitioner profile — the one check DEC-137 §4/§5's account-merge
/// eligibility needs from the Practitioner module, which no other module's <c>DbContext</c> can join.
/// Unlike <see cref="IEmptinessProbe"/> (a registry composed across ~15 sources), this is a single
/// yes/no answer from exactly one module, resolved directly by the Web-layer composition that also
/// resolves <see cref="IEmptinessCalculator"/> (docs/ui/pages/platform/users/spec.md → *Repair actions*).
/// Implemented in <c>FlowOS.Modules.Practitioner.Infrastructure</c>.
/// </summary>
public interface IPractitionerProfileConflictProbe
{
    Task<bool> HasProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
