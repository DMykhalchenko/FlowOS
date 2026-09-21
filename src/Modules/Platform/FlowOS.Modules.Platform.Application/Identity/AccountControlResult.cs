// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Identity;

// The change is committed by the time this exists; the notification is what can still have gone wrong.
public sealed record AccountControlResult(AccountNotificationOutcome Notification);
