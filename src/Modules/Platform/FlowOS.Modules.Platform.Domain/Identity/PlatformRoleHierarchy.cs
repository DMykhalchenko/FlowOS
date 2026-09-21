// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Identity;

// DEC-138 §1–§4: Owner ⊇ Admin ⊇ Operator ⊇ Support, and a person holds exactly one. BillingAdmin is
// deliberately absent — it stays unused, so it has no rank and can be neither granted nor policed here.
public static class PlatformRoleHierarchy
{
    // Lowest first, so a role's rank is its index and "at or above" is a comparison.
    private static readonly string[] RankedRoles =
        [FlowOSRoles.SupportAdmin, FlowOSRoles.PlatformOperator, FlowOSRoles.PlatformAdmin, FlowOSRoles.PlatformOwner];

    public static IReadOnlyList<string> Ranked => RankedRoles;

    public static bool IsRanked(string role) => Rank(role) >= 0;

    public static int Rank(string role) => Array.IndexOf(RankedRoles, role);

    public static IReadOnlyList<string> AtOrAbove(string lowestRole)
    {
        var rank = Rank(lowestRole);
        return rank < 0 ? [] : [.. RankedRoles.Skip(rank)];
    }

    // DEC-138 §4: Admin and Owner grant and revoke Support and Operator; only Owner grants or revokes Admin
    // or Owner. An actor below Admin manages no roles at all.
    public static bool MayManage(string actorRole, string targetRole)
        => targetRole switch
        {
            FlowOSRoles.SupportAdmin or FlowOSRoles.PlatformOperator =>
                actorRole is FlowOSRoles.PlatformAdmin or FlowOSRoles.PlatformOwner,
            FlowOSRoles.PlatformAdmin or FlowOSRoles.PlatformOwner => actorRole is FlowOSRoles.PlatformOwner,
            _ => false,
        };

    public static string? Highest(IEnumerable<string> roles)
        => roles.Where(IsRanked).OrderByDescending(Rank).FirstOrDefault();
}
