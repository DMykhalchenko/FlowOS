using FlowOS.Web.Errors;
using FlowOS.Web.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// D32-E4 (#8432) — an unhandled exception ends as a logged 500 carrying the code the person reads out to support.
public sealed class UnhandledExceptionMiddlewareTests
{
    private const string Id = "7f3a21c0aabbccddeeff001122334455";

    private sealed class ListLogger : ILogger<UnhandledExceptionMiddleware>
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception), exception));
    }

    private static DefaultHttpContext ContextWith(string? correlationId)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/me/feed";
        if (correlationId is not null)
            context.Items[CorrelationIdMiddleware.HttpContextKey] = correlationId;
        return context;
    }

    [Fact]
    public async Task AThrowingHandler_Answers500_AndLogsOnceWithTheCodeThePersonSees()
    {
        var logger = new ListLogger();
        var context = ContextWith(Id);

        await new UnhandledExceptionMiddleware(_ => throw new InvalidOperationException("boom"), logger).InvokeAsync(context);

        Assert.Equal(500, context.Response.StatusCode);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains(ErrorReference.Display(Id), entry.Message);
        Assert.IsType<InvalidOperationException>(entry.Exception);
    }

    [Fact]
    public async Task WithTheLabelMiddlewareOutside_TheFailureLeavesTheCodeCookie()
    {
        var logger = new ListLogger();
        var context = ContextWith(Id);
        var inner = new UnhandledExceptionMiddleware(_ => throw new InvalidOperationException("boom"), logger);

        await new ServerErrorReferenceMiddleware(inner.InvokeAsync).InvokeAsync(context);

        Assert.Contains($"{ErrorReference.CookieName}={Id}", context.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public async Task TheClientGoingAway_IsNotAFault()
    {
        var logger = new ListLogger();
        using var cts = new CancellationTokenSource();
        var context = ContextWith(Id);
        context.RequestAborted = cts.Token;
        cts.Cancel();

        await new UnhandledExceptionMiddleware(_ => throw new OperationCanceledException(cts.Token), logger).InvokeAsync(context);

        Assert.Empty(logger.Entries);
        Assert.Equal(200, context.Response.StatusCode);
    }

    [Fact]
    public async Task ACancellationNobodyAskedFor_IsStillAFault()
    {
        var logger = new ListLogger();
        var context = ContextWith(Id);

        await new UnhandledExceptionMiddleware(_ => throw new OperationCanceledException(), logger).InvokeAsync(context);

        Assert.Equal(500, context.Response.StatusCode);
        Assert.Single(logger.Entries);
    }

    [Fact]
    public async Task AnInvalidCorrelationId_IsNotWrittenToTheLog()
    {
        var logger = new ListLogger();
        var context = ContextWith("has spaces and a <script>");

        await new UnhandledExceptionMiddleware(_ => throw new InvalidOperationException("boom"), logger).InvokeAsync(context);

        Assert.Equal(500, context.Response.StatusCode);
        Assert.DoesNotContain("<script>", Assert.Single(logger.Entries).Message);
    }

    [Fact]
    public async Task AFailureAfterTheResponseStarted_IsNotSwallowed()
    {
        var logger = new ListLogger();
        var context = new DefaultHttpContext();
        context.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpResponseFeature>(new StartedResponseFeature());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UnhandledExceptionMiddleware(_ => throw new InvalidOperationException("late"), logger).InvokeAsync(context));
    }

    private sealed class StartedResponseFeature : Microsoft.AspNetCore.Http.Features.HttpResponseFeature
    {
        public override bool HasStarted => true;
    }
}
