using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Domain.Tenants;

public sealed class Tenant
{
    private readonly List<object> _events = [];

    public TenantId Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public TenantStatus Status { get; private set; } = TenantStatus.Active;

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    private Tenant() { }

    private Tenant(TenantId id, string name)
    {
        Id = id;
        Name = name;
    }

    public static Tenant Create(TenantId id, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("tenant.name_required");

        return new Tenant(id, name.Trim());
    }

    public void Suspend(string actor, string reason, DateTimeOffset now)
    {
        if (Status == TenantStatus.Suspended)
            return;
        if (Status == TenantStatus.Deactivated)
            throw new InvalidOperationException("tenant.already_deactivated");

        Status = TenantStatus.Suspended;
        _events.Add(new TenantSuspended(Id, actor, reason, now));
    }

    public void Activate(string actor, DateTimeOffset now)
    {
        if (Status == TenantStatus.Active)
            return;
        if (Status == TenantStatus.Deactivated)
            throw new InvalidOperationException("tenant.already_deactivated");

        Status = TenantStatus.Active;
        _events.Add(new TenantActivated(Id, actor, now));
    }

    public void Deactivate(string actor, string reason, DateTimeOffset now)
    {
        if (Status == TenantStatus.Deactivated)
            return;

        Status = TenantStatus.Deactivated;
        _events.Add(new TenantDeactivated(Id, actor, reason, now));
    }
}
