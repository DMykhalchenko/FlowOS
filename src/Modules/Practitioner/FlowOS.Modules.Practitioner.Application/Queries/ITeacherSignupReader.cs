// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Queries;

/// <summary>One teacher as the platform activation cohorts need them (#11814): when the profile was created and whether its page is ready (active, with a real slug). No name, no slug.</summary>
public sealed record TeacherSignup(PlatformActorId ActorId, DateTimeOffset SignedUpAtUtc, bool PageReady);

/// <summary>The platform's own accounts are left out, as in every list read of this module; a profile the operator hid from the catalogue is still a teacher and stays.</summary>
public interface ITeacherSignupReader
{
    Task<IReadOnlyList<TeacherSignup>> ListSignedUpSinceAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken);
}
