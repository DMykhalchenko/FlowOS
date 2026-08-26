// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Entitlements;

// A module-agnostic rank for IProEntitlementQuery.IsAtLeastAsync (#4476) — Platform's SubscriptionPlan is
// a Platform.Domain type and must not cross into BuildingBlocks (module boundary), so this is the shared
// vocabulary every module gates against instead. Never persisted, so — unlike SubscriptionPlan — the enum
// ordinal itself IS the price/capability rank; there is no separate rank table to keep in sync here.
public enum ProTier
{
    Starter = 0,
    Growth = 1,
    Business = 2,
}
