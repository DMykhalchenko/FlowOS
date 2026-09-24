// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application.Commands;

// #6095, DEC-137 §4/§6. Notification preferences are the one record type the decision does not move or
// resolve automatically: the survivor's own preferences win outright and the retired account's are simply
// dropped. DEC-137 §4's own scope table is headed "in the retired account's TENANT-NEUTRAL PLATFORM
// SCOPE" — so this covers every platform-scoped ("actor:<guid>"-addressed) preference concept the module
// holds for a person, not only the one table: `NotificationPreference` rows recorded under the
// "actor:<guid>" recipient scheme (still tenant-owned storage, since a person may hold rows in several
// tenants — see PlatformNotificationPreference.cs's own header for why the two keyspaces exist), plus the
// three platform-scoped (IPlatformOwned) aggregates keyed directly by actor id: PlatformNotificationPreference,
// PlatformQuietHours, PlatformDigestPreference. A "client:<guid>" preference row is keyed on a CRM Client's
// own id, which the merge never changes (DEC-137 §4's CRM-Client.Id exemption paragraph), so it is out of
// this module's reach without a cross-module reference the Architecture Rules forbid — and is not this
// handler's concern.
public sealed record DropNotificationPreferencesOnMergeCommand(Guid SurvivorAccountId, Guid RetiredAccountId);
