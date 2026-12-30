// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.DeepLinks;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// #13850 — where the main key of an event leads: the class in the app, everything else on the web.
public sealed class ShellTargetTests
{
    [Fact]
    public void AClass_OpensInTheApp() =>
        Assert.Equal("/me/feed?event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b", ShellTarget.InApp("/me/event/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b"));

    [Theory]
    [InlineData("/me/event/not-a-class")]
    [InlineData("/me/feed?group=studio&event=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b")]
    [InlineData("/me/notifications")]
    [InlineData("/me/payments")]
    public void AnyOtherPage_IsTheWebs(string href) => Assert.Null(ShellTarget.InApp(href));
}
