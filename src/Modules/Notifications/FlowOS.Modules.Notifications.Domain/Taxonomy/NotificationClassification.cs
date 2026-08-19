// SPDX-License-Identifier: Apache-2.0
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
}
