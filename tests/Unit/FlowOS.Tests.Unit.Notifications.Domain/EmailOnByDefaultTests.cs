// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

public sealed class EmailOnByDefaultTests
{
    [Fact]
    public void OnlyTheSeekLetters_AreOnWithoutBeingSwitchedOn()
    {
        Assert.False(NotificationTaxonomy.IsOffByDefault("seek.match", NotificationChannel.Email));
        Assert.True(NotificationTaxonomy.IsOffByDefault("interest.acknowledged", NotificationChannel.Email));
        Assert.False(NotificationTaxonomy.IsOffByDefault(PushSettingsCatalog.HallSeekKey, NotificationChannel.Email));
        Assert.False(NotificationTaxonomy.IsOffByDefault(PushSettingsCatalog.HallSeekOfferKey, NotificationChannel.Email));
        Assert.Equal(
            new[] { "seek.match", PushSettingsCatalog.HallSeekKey, PushSettingsCatalog.HallSeekOfferKey }.Order(),
            NotificationTaxonomy.RegisteredKeys.Where(NotificationTaxonomy.IsEmailOnByDefault).Order());
    }
}
