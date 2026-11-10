// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Domain.Hiding;

/// <summary>
/// This module's local projection of one actor's effective hiding level (DEC-139 items 3 and 7), built from <c>SubjectHidingChanged</c> and read locally — never by a query into Platform.
/// A row with level 0 (none) is kept, not deleted: its version is what stops an older, redelivered event from hiding a person who was cleared. Written only by the version-guarded upsert of the projection (a stored version is replaced only by a newer one), read by the public lists.
/// </summary>
public sealed class HiddenActor : IPlatformOwned
{
    private HiddenActor()
    {
    }

    public PlatformActorId ActorId { get; private set; }

    public int Level { get; private set; }

    public long Version { get; private set; }
}
