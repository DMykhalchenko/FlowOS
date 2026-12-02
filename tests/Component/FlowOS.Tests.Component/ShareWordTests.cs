// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #11966 (owner 02.12) — the share key of the owner's sheet, and every step that sends an iPhone user to Safari's share button,
// say «Поширити»: that is the button's name in Ukrainian iOS, and «Поділитися» names a button the person cannot find.
public sealed class ShareWordTests : FlowOSTestContext
{
    [Fact]
    public void TheShareKeyAndTheIphoneSteps_SayPoshyryty_InUkrainian()
    {
        var shared = Services.GetRequiredService<IStringLocalizer<SharedResource>>();
        var publicText = Services.GetRequiredService<IStringLocalizer<PublicResource>>();
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            string[] texts =
            [
                publicText["EventOwner.Share"].Value,
                publicText["Install.IosNoticeText"].Value,
                shared["Push.HowTo.IphoneStep1"].Value,
                shared["Notifications.Push.IosSteps"].Value,
            ];

            Assert.Equal("Поширити", texts[0]);
            Assert.All(texts, t => Assert.Contains("Поширити", t, StringComparison.Ordinal));
            Assert.All(texts, t => Assert.DoesNotContain("Поділитися", t, StringComparison.Ordinal));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
