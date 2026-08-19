// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Tenancy;

public readonly record struct TenantId(Guid Value)
{
    public static TenantId New() => new(Guid.NewGuid());

    // A platform-scoped sentinel (Guid.Empty) for records owned by the platform itself rather than any one
    // studio — e.g. a first-run onboarding nudge (#2876) addressed to a person who may have no home tenant
    // (a student is a client of studios, not a member of one). Not a real tenant: never use it to scope a
    // studio's business data, only platform-to-person records that are retrieved by recipient, not tenant.
    public static TenantId Platform => new(Guid.Empty);

    public static TenantId Parse(string value)
    {
        return new TenantId(Guid.Parse(value));
    }

    public static bool TryParse(string? value, out TenantId tenantId)
    {
        if (Guid.TryParse(value, out var parsed))
        {
            tenantId = new TenantId(parsed);
            return true;
        }

        tenantId = default;
        return false;
    }

    public override string ToString() => Value.ToString();
}
