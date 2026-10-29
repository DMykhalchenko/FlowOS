// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application.Commands;

// #8686, DEC-137 §4 (amended). The two person-keyed record types the original scope table did not name:
// the retired account's open and closed ActionItems MOVE to the survivor, and its PushSubscriptions are DROPPED
// (the retired account is kept, disabled, and must hold no live device endpoint). NotificationRequest is left
// where it is on purpose — it is a delivery log of what was sent to the retired address, not a live inbox —
// so this step never reads it. Notification preferences have their own step, DropNotificationPreferencesOnMergeHandler.
public sealed record MoveNotificationRecordsOnMergeCommand(Guid SurvivorAccountId, Guid RetiredAccountId);
