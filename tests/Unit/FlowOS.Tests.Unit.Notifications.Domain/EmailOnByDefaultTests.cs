// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

public sealed class EmailOnByDefaultTests
{
    [Fact]
    public void OnlyTheSeekMatchLetter_IsOnWithoutBeingSwitchedOn()
    {
        Assert.False(NotificationTaxonomy.IsOffByDefault("seek.match", NotificationChannel.Email));
        Assert.True(NotificationTaxonomy.IsOffByDefault("interest.acknowledged", NotificationChannel.Email));
        Assert.Equal(["seek.match"], NotificationTaxonomy.RegisteredKeys.Where(NotificationTaxonomy.IsEmailOnByDefault));
    }
}
