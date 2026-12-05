// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

public sealed class EmailOnByDefaultTests
{
    [Fact]
    public void OnlyTheSeekMatchLetter_IsOnWithoutBeingSwitchedOn() =>
        Assert.Equal(["seek.match"], NotificationTaxonomy.RegisteredKeys.Where(NotificationTaxonomy.IsEmailOnByDefault));
}
