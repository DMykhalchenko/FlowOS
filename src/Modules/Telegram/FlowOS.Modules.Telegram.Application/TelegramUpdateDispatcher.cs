// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using System.Diagnostics.Metrics;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Telegram.Application;

public sealed class TelegramUpdateDispatcher
{
    private static readonly ActivitySource ActivitySource = new("FlowOS.Telegram");

    private readonly IEnumerable<ITelegramUpdateHandler> _handlers;
    private readonly ITelegramDeduplicationStore _dedup;
    private readonly ILogger<TelegramUpdateDispatcher> _logger;
    private readonly Counter<long> _receivedCounter;
    private readonly Counter<long> _processedCounter;
    private readonly Counter<long> _failedCounter;
    private readonly Counter<long> _skippedCounter;
    private readonly Histogram<double> _handlerDuration;

    // #7244 — the meter of every Telegram counter (this dispatcher's and the Mini App auth counter in Web); ObservabilityExtensions registers it by this name.
    public const string MeterName = "FlowOS.Telegram";

    public TelegramUpdateDispatcher(
        IEnumerable<ITelegramUpdateHandler> handlers,
        ITelegramDeduplicationStore dedup,
        IMeterFactory meterFactory,
        ILogger<TelegramUpdateDispatcher> logger)
    {
        _handlers = handlers;
        _dedup = dedup;
        _logger = logger;

        var meter = meterFactory.Create(MeterName);
        _receivedCounter = meter.CreateCounter<long>("flowos_telegram_updates_received_total");
        _processedCounter = meter.CreateCounter<long>("flowos_telegram_updates_processed_total");
        _failedCounter = meter.CreateCounter<long>("flowos_telegram_updates_failed_total");
        _skippedCounter = meter.CreateCounter<long>("flowos_telegram_updates_skipped_total");
        _handlerDuration = meter.CreateHistogram<double>("flowos_telegram_handler_duration_seconds");
    }

    public async Task DispatchAsync(TenantId tenantId, TelegramUpdate update, CancellationToken cancellationToken)
    {
        var tenantIdStr = tenantId.Value.ToString();

        using var scope = _logger.BeginScope(new Dictionary<string, object>
        {
            ["TenantId"] = tenantIdStr,
            ["TelegramUpdateId"] = update.UpdateId,
            ["UpdateType"] = update.UpdateType,
            ["CorrelationId"] = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString()
        });

        _receivedCounter.Add(1,
            new KeyValuePair<string, object?>("tenant_id", tenantIdStr),
            new KeyValuePair<string, object?>("update_type", update.UpdateType));

        using var activity = ActivitySource.StartActivity("telegram.update.process");
        activity?.SetTag("tenant.id", tenantIdStr);
        activity?.SetTag("telegram.update_id", update.UpdateId);
        activity?.SetTag("telegram.update_type", update.UpdateType);

        if (await _dedup.IsDuplicateAsync(tenantId, update.UpdateId, cancellationToken))
        {
            _logger.LogDebug("Skipping duplicate update {UpdateId}", update.UpdateId);
            _skippedCounter.Add(1,
                new KeyValuePair<string, object?>("tenant_id", tenantIdStr),
                new KeyValuePair<string, object?>("reason", "duplicate"));
            return;
        }

        foreach (var handler in _handlers)
        {
            if (!handler.CanHandle(update))
                continue;

            var handlerName = handler.GetType().Name;
            activity?.SetTag("telegram.handler", handlerName);

            using var handlerScope = _logger.BeginScope(new Dictionary<string, object>
            {
                ["HandlerType"] = handlerName
            });

            var sw = Stopwatch.StartNew();
            try
            {
                await handler.HandleAsync(tenantId, update, cancellationToken);
                sw.Stop();

                _handlerDuration.Record(sw.Elapsed.TotalSeconds,
                    new KeyValuePair<string, object?>("tenant_id", tenantIdStr),
                    new KeyValuePair<string, object?>("handler", handlerName));

                _processedCounter.Add(1,
                    new KeyValuePair<string, object?>("tenant_id", tenantIdStr),
                    new KeyValuePair<string, object?>("update_type", update.UpdateType),
                    new KeyValuePair<string, object?>("handler", handlerName));

                await _dedup.MarkProcessedAsync(tenantId, update.UpdateId, cancellationToken);
                return;
            }
            catch (Exception ex)
            {
                sw.Stop();
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);

                _failedCounter.Add(1,
                    new KeyValuePair<string, object?>("tenant_id", tenantIdStr),
                    new KeyValuePair<string, object?>("update_type", update.UpdateType),
                    new KeyValuePair<string, object?>("error_type", ex.GetType().Name));

                _logger.LogError(ex, "Handler {HandlerType} failed for update {UpdateId}", handlerName, update.UpdateId);
                throw;
            }
        }

        // Falling out of the loop means NO handler claimed this update. Until #3051 that was a
        // bare `return`: no log, no metric, no dedup row — indistinguishable from success at every
        // observable layer. It is how a deserialization defect took the entire inbound Telegram
        // surface offline while the webhook answered 200, Telegram reported zero delivery errors,
        // and the admin UI kept saying "connected". An update nobody handles is a fact worth
        // stating, whether it is an unknown command or a bug upstream of the handlers.
        _logger.LogWarning(
            "No handler matched Telegram update {UpdateId} of type {UpdateType} (message text present: {HasText}, callback data present: {HasCallback})",
            update.UpdateId, update.UpdateType, update.MessageText is not null, update.CallbackData is not null);
        _skippedCounter.Add(1,
            new KeyValuePair<string, object?>("tenant_id", tenantIdStr),
            new KeyValuePair<string, object?>("update_type", update.UpdateType),
            new KeyValuePair<string, object?>("reason", "no_handler"));
    }
}
