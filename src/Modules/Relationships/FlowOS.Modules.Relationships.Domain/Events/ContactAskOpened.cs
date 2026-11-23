// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

// The person's answer «Відкрити»: the channels they chose to open (flags, not the contact itself). The asker is never told which (DEC-422 item 2); a consumer that turns the answer into the person's switches reads them here.
public sealed record ContactAskOpened(
    ContactRequestId RequestId,
    PlatformActorId StudentId,
    ContactAskerRef Asker,
    bool OpensPhone,
    bool OpensEmail,
    DateTimeOffset OccurredAtUtc);
