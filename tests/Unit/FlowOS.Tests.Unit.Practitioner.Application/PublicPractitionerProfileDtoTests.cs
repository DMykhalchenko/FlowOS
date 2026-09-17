// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

public sealed class PublicPractitionerProfileDtoTests
{
    // #5806 — PractitionerProfile.Create refuses an email-shaped name outright (#5737), so a row this
    // shaped can only exist in production from before that guard shipped. Simulated the same way
    // StudioCollaborationTests fakes a pre-migration aggregate state: build a valid profile, then
    // reflectively overwrite the field EF materialization would set directly from a legacy row.
    private static void ForceLegacyDisplayName(PractitionerProfile profile, string legacyDisplayName)
        => typeof(PractitionerProfile)
            .GetProperty(nameof(PractitionerProfile.DisplayName))!
            .SetValue(profile, legacyDisplayName);

    [Fact]
    public void From_LegacyEmailShapedDisplayName_ReturnsOnlyTheLocalPart()
    {
        var profile = PractitionerProfile.Create(PlatformActorId.New(), "Placeholder");
        ForceLegacyDisplayName(profile, "stand.student@demo.flowos.ua");

        var dto = PublicPractitionerProfileDto.From(profile);

        Assert.Equal("stand.student", dto.DisplayName);
    }

    [Fact]
    public void From_OrdinaryDisplayName_IsUnchanged()
    {
        var profile = PractitionerProfile.Create(PlatformActorId.New(), "Olena Kovalenko");

        var dto = PublicPractitionerProfileDto.From(profile);

        Assert.Equal("Olena Kovalenko", dto.DisplayName);
    }
}
