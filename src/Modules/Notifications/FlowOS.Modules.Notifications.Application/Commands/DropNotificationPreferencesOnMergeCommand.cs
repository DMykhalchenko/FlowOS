// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application.Commands;

// #6095, DEC-137 §4/§6. Notification preferences are the one record type the decision does not move or
// resolve automatically: the survivor's own preferences win outright and the retired account's are simply
// dropped, per tenant, for its "actor:<guid>" recipient rows. A "client:<guid>" preference row is keyed on
// a CRM Client's own id, which the merge never changes (DEC-137 §4's CRM-Client.Id exemption paragraph), so
// it is out of this module's reach without a cross-module reference the Architecture Rules forbid — and is
// not this handler's concern.
public sealed record DropNotificationPreferencesOnMergeCommand(Guid SurvivorAccountId, Guid RetiredAccountId);
