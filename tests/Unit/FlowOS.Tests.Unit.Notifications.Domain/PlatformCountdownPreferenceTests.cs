// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

public sealed class PlatformCountdownPreferenceTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.From(Guid.NewGuid());

    [Theory]
    [InlineData(CountdownThreshold.Off)]
    [InlineData(CountdownThreshold.Minutes15)]
    [InlineData(CountdownThreshold.Minutes30)]
    [InlineData(CountdownThreshold.Minutes60)]
    public void Create_KeepsTheOption(CountdownThreshold threshold)
    {
        var preference = PlatformCountdownPreference.Create(Actor, threshold);

        Assert.Equal(threshold, preference.Threshold);
        Assert.IsType<PlatformCountdownPreferenceUpdated>(Assert.Single(preference.DomainEvents));
    }

    [Fact]
    public void Set_SameValueTwice_RaisesNothing()
    {
        var preference = PlatformCountdownPreference.Create(Actor, CountdownThreshold.Minutes15);
        preference.ClearDomainEvents();

        preference.Set(CountdownThreshold.Minutes15);

        Assert.Empty(preference.DomainEvents);
    }

    [Fact]
    public void Set_UnknownValue_IsRefusedAndKeepsTheOldOne()
    {
        var preference = PlatformCountdownPreference.Create(Actor, CountdownThreshold.Minutes15);

        var error = Assert.Throws<InvalidOperationException>(() => preference.Set((CountdownThreshold)45));

        Assert.Equal("notification.countdown_unknown_threshold", error.Message);
        Assert.Equal(CountdownThreshold.Minutes15, preference.Threshold);
    }

    [Fact]
    public void Default_IsOneHour() => Assert.Equal(CountdownThreshold.Minutes60, CountdownThresholdDefault.Value);
}
