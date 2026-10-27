// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// Audit #8612, Stage 4 — the PlatformDigestPreference aggregate. DigestPolicyTests covers eligibility and the daily boundary; the aggregate
// that stores the person's choice had no test of its own.
public sealed class PlatformDigestPreferenceTests
{
    private static readonly PlatformActorId Actor = new(Guid.Parse("33333333-4444-4555-8666-777777777777"));

    [Fact]
    public void Create_StoresTheCadence_AndRaisesTheEvent()
    {
        var preference = PlatformDigestPreference.Create(Actor, DigestCadence.Daily);

        Assert.Equal(Actor, preference.ActorId);
        Assert.Equal(DigestCadence.Daily, preference.Cadence);
        var updated = Assert.Single(preference.DomainEvents.OfType<PlatformDigestPreferenceUpdated>());
        Assert.Equal(Actor, updated.ActorId);
        Assert.Equal(DigestCadence.Daily, updated.Cadence);
    }

    [Fact]
    public void Set_ChangesTheCadence_AndRaisesAnEventEachTime()
    {
        var preference = PlatformDigestPreference.Create(Actor, DigestCadence.Off);
        preference.ClearDomainEvents();

        preference.Set(DigestCadence.Daily);
        preference.Set(DigestCadence.Off);

        Assert.Equal(DigestCadence.Off, preference.Cadence);
        Assert.Equal(
            [DigestCadence.Daily, DigestCadence.Off],
            preference.DomainEvents.OfType<PlatformDigestPreferenceUpdated>().Select(e => e.Cadence));
    }
}
