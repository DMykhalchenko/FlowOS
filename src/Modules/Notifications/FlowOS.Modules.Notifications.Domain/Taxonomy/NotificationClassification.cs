// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// A notification type's place in the taxonomy: its Category and Priority, plus the two preference policies
// DERIVED from the category. The policies are computed, never stored twice — the category is the single
// source, so "Transactional is non-opt-outable" cannot drift out of agreement with the category itself.
// Produced by NotificationTaxonomy.Classify.
public readonly record struct NotificationClassification(
    NotificationCategory Category,
    NotificationPriority Priority)
{
    // A Transactional type can never be fully turned off (INV #2859): suppressing a receipt would hide the
    // consequence of the person's own action. Every other category is opt-out-able.
    public bool IsOptOutable => Category is not NotificationCategory.Transactional;

    // Marketing is off until the person explicitly enables it; every other category is on by default.
    public bool IsOptInOnly => Category is NotificationCategory.Marketing;

    // DEC-336 D42-C2 / K-C2 (#7622): e-mail is only the mandatory by default. A non-mandatory type (every opt-out-able one: hints, the digest)
    // reaches the inbox only after the person switches it on; the other channels keep their own default.
    public bool IsOffByDefaultOn(NotificationChannel channel) => channel is NotificationChannel.Email && IsOptOutable;
}
