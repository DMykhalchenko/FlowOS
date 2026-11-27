// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Errors;
using FlowOS.Web.Observability;

namespace FlowOS.Web.Middleware;

// D32-E4 (#8432) — an exception nobody handled used to end as the server's own blank 500: StatusCodePages never saw a
// status to redirect, so /error/500 was unreachable by the failure it exists for. This turns it into a plain 500 the
// pipeline already knows how to label (ServerErrorReferenceMiddleware, outside) and redirect (StatusCodePages, further out).
//
// It logs once, with the code the person will read out to support, and does not rethrow — a rethrow would be logged a
// second time by the server. Two exceptions to "catch everything": the client going away (nobody is left to answer, and
// it is not a fault), and a response that has already started (the status is sent; the connection is aborted by letting
// the exception continue, as before). Blazor circuit errors are a different path (ErrorBoundary, component-canon §10).
internal sealed class UnhandledExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<UnhandledExceptionMiddleware> _logger;

    public UnhandledExceptionMiddleware(RequestDelegate next, ILogger<UnhandledExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            var code = context.Items[CorrelationIdMiddleware.HttpContextKey] is string id && ErrorReference.IsValid(id)
                ? ErrorReference.Display(id)
                : "-";
            _logger.LogError(ex, "Unhandled exception on {Method} {Path}; error code {ErrorCode}",
                context.Request.Method, SecretPathRedactionEnricher.Redact(context.Request.Path.Value ?? string.Empty), code);

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        }
    }
}
