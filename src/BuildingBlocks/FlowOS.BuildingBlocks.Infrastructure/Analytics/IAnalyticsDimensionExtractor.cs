// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.BuildingBlocks.Infrastructure.Analytics;

// A small per-event-type extractor registry (#4149 DoD): each implementation recognizes the event
// types it knows how to turn into fact-table dimensions and declines every other row. The caller
// (AnalyticsProjector) must treat a thrown exception the same as a declined row — an implementation
// that inspects Payload can meet malformed JSON, and one bad row must count generically and move on,
// never stall the cursor.
public interface IAnalyticsDimensionExtractor
{
    bool TryExtract(OutboxMessage message, out string provider, out string outcome);
}
