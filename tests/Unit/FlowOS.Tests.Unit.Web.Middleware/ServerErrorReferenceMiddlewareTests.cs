using FlowOS.Web.Errors;
using FlowOS.Web.Middleware;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// D32-K-E4 (#7529) — a 500 leaves the request's correlation id for /error/500; nothing else does, and what is
// carried is an opaque id, never a message.
public sealed class ServerErrorReferenceMiddlewareTests
{
    private const string Id = "7f3a21c0aabbccddeeff001122334455";

    private static DefaultHttpContext ContextWith(string? correlationId, string path = "/me/feed")
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        if (correlationId is not null)
            context.Items[CorrelationIdMiddleware.HttpContextKey] = correlationId;
        return context;
    }

    private static string SetCookies(HttpContext context) => context.Response.Headers.SetCookie.ToString();

    [Fact]
    public async Task A500_LeavesTheCorrelationIdAndTheRetryPath()
    {
        var context = ContextWith(Id);
        await new ServerErrorReferenceMiddleware(c => { c.Response.StatusCode = 500; return Task.CompletedTask; })
            .InvokeAsync(context);

        var cookies = SetCookies(context);
        Assert.Contains($"{ErrorReference.CookieName}={Id}", cookies);
        Assert.Contains($"{ErrorReference.FromCookieName}=", cookies);
        Assert.Contains("httponly", cookies, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/error", cookies, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(404)]
    [InlineData(403)]
    public async Task AnyOtherStatus_LeavesNothing(int status)
    {
        var context = ContextWith(Id);
        await new ServerErrorReferenceMiddleware(c => { c.Response.StatusCode = status; return Task.CompletedTask; })
            .InvokeAsync(context);

        Assert.Equal(string.Empty, SetCookies(context));
    }

    [Theory]
    [InlineData("short")]
    [InlineData("has spaces and a <script>")]
    [InlineData("a-valid-looking-id;but=a-cookie-attribute")]
    public async Task AClientSuppliedIdOfTheWrongShape_IsNotCarried(string id)
    {
        var context = ContextWith(id);
        await new ServerErrorReferenceMiddleware(c => { c.Response.StatusCode = 500; return Task.CompletedTask; })
            .InvokeAsync(context);

        Assert.Equal(string.Empty, SetCookies(context));
    }

    [Theory]
    [InlineData("7f3a21c0aabbcc", "7F3A-21C0")]
    [InlineData("ab", "AB")]
    public void Display_IsTheFirstEightInGroupsOfFour(string id, string expected) =>
        Assert.Equal(expected, ErrorReference.Display(id));

    [Theory]
    [InlineData("/me/feed", "/me/feed")]
    [InlineData("/s/demo?x=1", "/s/demo?x=1")]
    [InlineData("//evil.example/x", null)]
    [InlineData("/\\evil.example", null)]
    [InlineData("https://evil.example", null)]
    [InlineData("/error/500", null)]
    [InlineData(null, null)]
    public void LocalReturnPath_AcceptsOnlyALocalNonErrorPath(string? path, string? expected) =>
        Assert.Equal(expected, ErrorReference.LocalReturnPath(path));
}
