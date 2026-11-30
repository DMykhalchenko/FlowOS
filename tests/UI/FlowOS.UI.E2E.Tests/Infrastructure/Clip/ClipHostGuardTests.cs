// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

public sealed class ClipHostGuardTests
{
    [Theory]
    [InlineData("https://stand.example/app.css", "https://stand.example", true)]
    [InlineData("https://STAND.example/x?y=1", "https://stand.example/", true)]
    [InlineData("http://localhost:5000/_blazor", "http://localhost:5000", true)]
    [InlineData("data:image/png;base64,AAAA", "https://stand.example", true)]
    [InlineData("blob:https://stand.example/1", "https://stand.example", true)]
    [InlineData("https://www.googletagmanager.com/gtm.js", "https://stand.example", false)]
    [InlineData("https://stand.example.evil.test/", "https://stand.example", false)]
    [InlineData("http://localhost:5001/", "http://localhost:5000", false)]
    [InlineData("http://stand.example/", "https://stand.example", false)]
    [InlineData("not a url", "https://stand.example", false)]
    public void Allows_OnlyTheStandsOwnOrigin(string request, string stand, bool expected) =>
        Assert.Equal(expected, ClipHostGuard.Allows(request, stand));
}
