using FlowOS.Modules.Telegram.Application;

namespace FlowOS.Web.Telegram;

internal static class TelegramWebhookEndpoints
{
    internal static IEndpointRouteBuilder MapTelegramWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/telegram/webhook/{tenantToken}", async (
            string tenantToken,
            HttpRequest request,
            ITelegramWebhookProcessor processor,
            CancellationToken ct) =>
        {
            using var reader = new StreamReader(request.Body);
            var rawJson = await reader.ReadToEndAsync(ct);
            await processor.ProcessAsync(tenantToken, rawJson, ct);
            return Results.Ok();
        });

        return app;
    }
}
