// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Web.Scheduling;

// DEC-377 / #8294 — marks the outbox handlers that write the person · occurrence read model, so the rebuild (and its check) can replay the
// log through exactly these and nothing else. Every one of them re-reads the state its event speaks of and writes THAT, which is what makes
// a replay land on the current truth in any order.
public interface IOccurrenceRelationEventHandler : IOutboxEventHandler
{
}
