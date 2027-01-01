// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>A recipient as the one string the visitor's browser and a page carry: «space:…» or «teacher:…».</summary>
public static class AdsRecipientKey
{
    private const string SpacePrefix = "space:";
    private const string TeacherPrefix = "teacher:";

    public static string Of(AdsRecipient recipient) => recipient switch
    {
        AdsRecipient.Space space => $"{SpacePrefix}{space.TenantId.Value:N}",
        AdsRecipient.Teacher teacher => $"{TeacherPrefix}{teacher.ActorId.Value:N}",
        _ => throw new ArgumentOutOfRangeException(nameof(recipient)),
    };

    public static AdsRecipient? Parse(string? key)
    {
        if (key is null)
            return null;
        if (key.StartsWith(SpacePrefix, StringComparison.Ordinal) && Guid.TryParseExact(key[SpacePrefix.Length..], "N", out var tenant))
            return new AdsRecipient.Space(new TenantId(tenant));
        if (key.StartsWith(TeacherPrefix, StringComparison.Ordinal) && Guid.TryParseExact(key[TeacherPrefix.Length..], "N", out var actor))
            return new AdsRecipient.Teacher(new PlatformActorId(actor));
        return null;
    }
}
