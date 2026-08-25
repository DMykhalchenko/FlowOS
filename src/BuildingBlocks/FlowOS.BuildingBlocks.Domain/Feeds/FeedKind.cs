// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Feeds;

// Persisted as a string by every consumer (not ordinal) — this set is expected to grow (today: the
// public iCal calendar feed; plausible future: other export formats) per AGENTS.md's append-only-enum rule.
public enum FeedKind
{
    PublicCalendar = 0,
}
