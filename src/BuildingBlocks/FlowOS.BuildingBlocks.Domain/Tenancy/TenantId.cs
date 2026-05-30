namespace FlowOS.BuildingBlocks.Domain.Tenancy;

public readonly record struct TenantId(Guid Value)
{
    public static TenantId New() => new(Guid.NewGuid());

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
