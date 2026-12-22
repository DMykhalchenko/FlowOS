// SPDX-License-Identifier: Apache-2.0
using Xunit;
using FlowOS.App.DeepLinks;

namespace FlowOS.Tests.Unit.App;

public sealed class ShellDeepLinkTests
{
    [Theory]
    [InlineData("https://flowos.in.ua/", "/")]
    [InlineData("https://flowos.in.ua/s/olena", "/s/olena")]
    [InlineData("https://FLOWOS.IN.UA/classes?day=2026-12-22", "/classes?day=2026-12-22")]
    [InlineData("https://flowos.in.ua/me/messages#last", "/me/messages")]
    public void ALinkOfTheProductsOwnHost_BecomesItsRelativePathAndQuery(string link, string expected) =>
        Assert.Equal(expected, ShellDeepLink.TryToRelative(link));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("flowos://open/classes")]
    [InlineData("http://flowos.in.ua/classes")]
    [InlineData("https://flowos.in.ua.evil.example/classes")]
    [InlineData("https://evil.example/https://flowos.in.ua/classes")]
    [InlineData("https://staging.flowos.in.ua/classes")]
    [InlineData("https://flowos.in.ua:8443/classes")]
    [InlineData("/classes")]
    public void AnythingElse_IsNotTheAppsLink(string? link) =>
        Assert.Null(ShellDeepLink.TryToRelative(link));
}
