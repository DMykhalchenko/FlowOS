// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using Xunit;

namespace FlowOS.Tests.Component;

// #6995 / DEC-161 (option d) — the team-chat "feedback captured" signal is a structured Information log
// line a Grafana/Loki rule (flowos-ops#2255) matches; there is no app->chat integration. Two things the
// rule and the privacy contract depend on and that nothing else guards: exactly one Information line per
// durably-captured submission carrying the STABLE token the rule matches on, and NO submitter PII in it.
public sealed class FeedbackCapturedObservabilityLogHandlerTests
{
    private static readonly Guid SubmissionId = Guid.NewGuid();
    private static readonly DateTimeOffset Submitted = new(2026, 8, 19, 6, 30, 0, TimeSpan.Zero);

    private const string Name = "Margaret";
    private const string Email = "visitor@example.com";
    private const string Body = "The booking flow is confusing on mobile.";

    [Fact]
    public async Task HandleAsync_EmitsExactlyOneInformationLine_CarryingTheStableTokenAndSubmissionId()
    {
        var logger = new RecordingLogger<FeedbackCapturedObservabilityLogHandler>();
        var handler = new FeedbackCapturedObservabilityLogHandler(logger);

        await handler.HandleAsync(Message(), CancellationToken.None);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains(FeedbackCapturedObservabilityLogHandler.CapturedEventToken, entry.Message, StringComparison.Ordinal);
        Assert.Contains(SubmissionId.ToString(), entry.Message, StringComparison.OrdinalIgnoreCase);

        // The token must also land as a structured attribute, so the Loki rule can match a field and not
        // only the rendered body. {Event} is the property name in the message template.
        var eventProp = Assert.Single(entry.State, p => p.Key == "Event");
        Assert.Equal(FeedbackCapturedObservabilityLogHandler.CapturedEventToken, eventProp.Value?.ToString());
    }

    [Fact]
    public async Task HandleAsync_NeverLogsSubmitterPii()
    {
        // The message carries name, email and body; the triage signal must leak none of them — not in the
        // rendered line, not in any structured property.
        var logger = new RecordingLogger<FeedbackCapturedObservabilityLogHandler>();
        var handler = new FeedbackCapturedObservabilityLogHandler(logger);

        await handler.HandleAsync(Message(), CancellationToken.None);

        var entry = Assert.Single(logger.Entries);
        foreach (var pii in new[] { Name, Email, Body })
        {
            Assert.DoesNotContain(pii, entry.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(entry.State, p => (p.Value?.ToString() ?? string.Empty).Contains(pii, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task HandleAsync_Redelivered_EmitsTheLineEachTime()
    {
        // At-least-once redelivery (IOutboxEventHandler contract) re-emits the best-effort signal; a
        // duplicate attention ping is harmless, unlike the admin alerter which dedups. Pinned so a future
        // "dedup here too" change is a deliberate decision, not an accident.
        var logger = new RecordingLogger<FeedbackCapturedObservabilityLogHandler>();
        var handler = new FeedbackCapturedObservabilityLogHandler(logger);

        await handler.HandleAsync(Message(), CancellationToken.None);
        await handler.HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(2, logger.Entries.Count);
    }

    private static OutboxMessage Message() =>
        OutboxMessage.For(
            null,
            "FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionCaptured",
            JsonSerializer.Serialize(new
            {
                SubmissionId = new { Value = SubmissionId },
                Name,
                Email = new { Value = Email },
                Message = Body,
                SubmittedAtUtc = Submitted,
            }),
            DateTimeOffset.UtcNow);

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<Entry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var pairs = state as IReadOnlyList<KeyValuePair<string, object?>> ?? [];
            Entries.Add(new Entry(logLevel, formatter(state, exception), pairs));
        }
    }

    private sealed record Entry(LogLevel Level, string Message, IReadOnlyList<KeyValuePair<string, object?>> State);
}
