// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Domain.Events;

// Mirrors TelegramIdentityBindingCreated — raised when an inbound webhook contact's PSID/IGSID has
// never been seen before, so a Pending binding is recorded with no FlowOS person attached yet.
public sealed record MessengerIdentityBindingCreated(
    TenantId TenantId,
    MessengerBindingId BindingId,
    MetaPageId PageId,
    MessengerSurface Surface,
    DateTimeOffset OccurredAtUtc);
