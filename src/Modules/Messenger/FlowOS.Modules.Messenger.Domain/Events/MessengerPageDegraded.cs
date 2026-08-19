// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Domain.Events;

public sealed record MessengerPageDegraded(
    TenantId TenantId,
    MetaPageId PageId,
    MessengerSurface Surface,
    string Reason,
    DateTimeOffset OccurredAtUtc);
