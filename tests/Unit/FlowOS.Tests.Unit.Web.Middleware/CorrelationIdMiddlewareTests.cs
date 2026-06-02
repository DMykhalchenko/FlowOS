using FlowOS.Web.Middleware;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class CorrelationIdMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_SetsResponseHeader_WhenNoIncomingHeader()
    {
        var context = new DefaultHttpContext();
        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        var responseValue = context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString();
        Assert.False(string.IsNullOrWhiteSpace(responseValue));
        Assert.True(Guid.TryParseExact(responseValue, "N", out _));
    }

    [Fact]
    public async Task InvokeAsync_PropagatesIncomingCorrelationId()
    {
        const string existing = "abc123";
        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = existing;
        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        Assert.Equal(existing, context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString());
        Assert.Equal(existing, context.Items[CorrelationIdMiddleware.HttpContextKey]);
    }

    [Fact]
    public async Task InvokeAsync_StoresCorrelationIdInHttpContextItems()
    {
        var context = new DefaultHttpContext();
        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);

        Assert.True(context.Items.ContainsKey(CorrelationIdMiddleware.HttpContextKey));
        Assert.NotNull(context.Items[CorrelationIdMiddleware.HttpContextKey]);
    }
}
