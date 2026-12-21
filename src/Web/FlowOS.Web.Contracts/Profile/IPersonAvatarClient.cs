// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Profile;

// #2666 — THE PERSON'S FACE, WHICH THE PRODUCT HAD NOWHERE TO PUT.
//
// The avatar hung off `PractitionerProfile`, and a student has no practitioner profile — so a student could
// not have an avatar at all. Not a failing upload: there was no control to press, no column to write, and
// the student hero returned `AvatarRef: null` as a literal. The page looked finished.
//
// The IMAGE was always the person's — the practitioner path uploads it under `MediaScope.ForPlatform(actorId)`,
// keyed to the human, not to a studio or a role. Only the POINTER was filed under a role. This client writes
// the pointer where the image already lived.
public interface IPersonAvatarClient
{
    Task<string?> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    /// Faces for many people at once. The feeds render a row per teacher and a row per new student —
    /// resolving each face with its own round-trip would be one query per row (#2681).
    Task<IReadOnlyDictionary<Guid, string>> GetManyAsync(
        IReadOnlyCollection<PlatformActorId> actorIds, CancellationToken cancellationToken);

    /// Uploads the image and points the person at it. Returns the ref the person now has: the new one, or the stored one when a concurrent
    /// change of the account kept the pointer from moving.
    Task<string?> SetAsync(
        PlatformActorId actorId, string contentType, Stream stream, CancellationToken cancellationToken);

    Task ClearAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
