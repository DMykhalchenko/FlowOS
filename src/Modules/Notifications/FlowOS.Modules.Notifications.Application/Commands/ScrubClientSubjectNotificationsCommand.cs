// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Notifications.Application.Commands;

// #8685 — a studio erased a client (CRM ClientDataErased): the notifications ABOUT them, addressed to somebody else, lose their name and notes.
public sealed record ScrubClientSubjectNotificationsCommand(TenantId TenantId, Guid ClientId);
