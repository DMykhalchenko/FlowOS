// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// The disciplines of the system catalogue that a teacher has put on their own profile (D49-D8, #7669) — the list a class may take its discipline from.
/// A person's own («своя», D49-D7) discipline is not in the catalogue and never a class's, so it is not here. The profile belongs to the person, not to a studio, so there is no tenant to ask under;
/// Scheduling reads it through this contract because it must not reference Practitioner.
/// </summary>
public interface ITeacherOwnDisciplinesReader
{
    /// <summary>The catalogue keys on the person's profile; empty for a person with no profile.</summary>
    Task<IReadOnlyList<string>> GetAsync(PlatformActorId actor, CancellationToken cancellationToken);
}
