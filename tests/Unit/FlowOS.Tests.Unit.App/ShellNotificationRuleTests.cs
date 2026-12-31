// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using FlowOS.Web.Settings;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// #13890 — what the push row says by what the phone answers.
public sealed class ShellNotificationRuleTests
{
    [Theory]
    [InlineData(true, true, true, false, DevicePushState.On)]
    [InlineData(true, false, false, false, DevicePushState.On)]
    [InlineData(false, true, false, false, DevicePushState.CanAsk)]
    [InlineData(false, true, true, true, DevicePushState.CanAsk)]
    [InlineData(false, true, true, false, DevicePushState.Denied)]
    [InlineData(false, false, false, false, DevicePushState.Denied)]
    public void TheRow_SaysWhatThePhoneAllows(bool on, bool phoneAsks, bool asked, bool mayAskAgain, DevicePushState expected) =>
        Assert.Equal(expected, ShellNotificationRule.StateOf(on, phoneAsks, asked, mayAskAgain));
}
