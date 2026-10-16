// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>
/// Where a page of messages stops. The instant alone is not a position: two messages sent at the same instant that straddle a
/// page boundary would drop one. The pair (instant, id) is total, so a page is «strictly older than this cursor» in the order
/// (SentAt, Id) descending.
/// </summary>
public readonly record struct MessageCursor(DateTimeOffset SentAt, MessageId Id);
