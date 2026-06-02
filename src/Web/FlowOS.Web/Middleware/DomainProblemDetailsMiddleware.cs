using FlowOS.BuildingBlocks.Application.Errors;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace FlowOS.Web.Middleware;

/// <summary>
/// Translates domain InvalidOperationException with a dot-namespaced error code into
/// a RFC 7807 Problem Details JSON response. Culture is resolved from the Accept-Language header.
/// </summary>
internal sealed class DomainProblemDetailsMiddleware
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly RequestDelegate _next;

    public DomainProblemDetailsMiddleware(RequestDelegate next) => _next = next;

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

    private static bool IsDomainErrorCode(string message) =>
        message.Contains('.') && !message.Contains(' ') && !message.Contains('\n');

    private static string? ResolveCulture(HttpContext context)
    {
        var header = context.Request.Headers.AcceptLanguage.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(header)) return null;
        return header.Split(',', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
    }
}
