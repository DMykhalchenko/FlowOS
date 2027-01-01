// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Domain.AdsConversions;

/// <summary>A visitor's permission to a teacher. One row per teacher and visitor.</summary>
public sealed class TeacherAdClickPermission : AdClickPermission, IPlatformOwned
{
    public PlatformActorId ActorId { get; private set; }

    private TeacherAdClickPermission() { }

    public static TeacherAdClickPermission Of(PlatformActorId actorId, Guid visitorKey)
    {
        var permission = new TeacherAdClickPermission { ActorId = actorId };
        permission.For(visitorKey);
        return permission;
    }
}
