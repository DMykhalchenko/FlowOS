// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The only part of a saved card ever shown or read back: the brand and the last four digits. Everything
// else about the card lives behind the opaque RecurringToken and never leaves the provider.
public readonly record struct CardDisplay(string Brand, string Last4);
