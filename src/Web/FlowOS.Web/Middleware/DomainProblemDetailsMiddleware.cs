// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace FlowOS.Web.Middleware;

/// <summary>
/// Translates domain InvalidOperationException with a dot-namespaced error code into
/// a RFC 7807 Problem Details JSON response. Culture follows the request's resolved culture (the
/// RequestLocalization provider chain: user setting → cookie → Accept-Language → default), falling
/// back to the Accept-Language header if the culture feature is absent (#1018).
/// </summary>
internal sealed class DomainProblemDetailsMiddleware
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly RequestDelegate _next;

    // Built once, when the pipeline is: the place this host starts listening for codes with no text (#13171), in a circuit as well as here.
    public DomainProblemDetailsMiddleware(RequestDelegate next, ILogger<DomainProblemDetailsMiddleware> logger)
    {
        _next = next;
        FlowOS.Web.Errors.MissingRefusalTextLog.Attach(logger);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (InvalidOperationException ex) when (IsDomainErrorCode(ex.Message))
        {
            var code = ex.Message;
            var culture = ResolveCulture(context);
            var status = DomainErrorLocalizer.HttpStatusFor(code);
            var message = DomainErrorLocalizer.Localize(code, culture);

            context.Response.StatusCode = status;
            context.Response.ContentType = "application/problem+json";

            var problem = new ProblemDetails
            {
                Status = status,
                Title = message,
                Type = $"https://flowos.app/errors/{code}",
                Extensions = { ["errorCode"] = code }
            };

            await context.Response.WriteAsync(JsonSerializer.Serialize(problem, JsonOptions));
        }
    }

    // #5417 — moved to DomainErrorLocalizer so the webhook endpoint asks the SAME question. Two copies
    // of this predicate would drift, and the drift is what let a 422 reach Telegram.
    private static bool IsDomainErrorCode(string message) =>
        DomainErrorLocalizer.IsDomainErrorCode(message);

    private static string? ResolveCulture(HttpContext context)
    {
        // RequestLocalization (runs before the exception reaches this outer middleware) sets the
        // resolved culture on the context as a feature — prefer it so the message honours the user's
        // selected language, not just the browser's Accept-Language.
        var resolved = context.Features.Get<IRequestCultureFeature>()?.RequestCulture.UICulture.Name;
        if (!string.IsNullOrWhiteSpace(resolved)) return resolved;

        var header = context.Request.Headers.AcceptLanguage.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(header)) return null;
        return header.Split(',', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
    }
}
