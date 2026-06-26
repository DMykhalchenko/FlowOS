using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Entities;

public sealed class Hall : ITenantOwned
{
    private readonly List<object> _domainEvents = [];

    public HallId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int Capacity { get; private set; }
    public string? Equipment { get; private set; }
    public string? PhotoUrl { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private Hall() { }

    private Hall(HallId id, TenantId tenantId, string name, int capacity, string? equipment, string? photoUrl)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        Capacity = capacity;
        Equipment = equipment;
        PhotoUrl = photoUrl;
    }

    public static Hall Create(TenantId tenantId, string name, int capacity, string? equipment = null, string? photoUrl = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("schedule.hall_name_required");
        if (name.Length > 120)
            throw new InvalidOperationException("schedule.hall_name_too_long");
        if (capacity <= 0)
            throw new InvalidOperationException("schedule.hall_capacity_invalid");

        var hall = new Hall(HallId.New(), tenantId, name.Trim(), capacity, equipment?.Trim(), photoUrl?.Trim());
        hall._domainEvents.Add(new HallCreated(tenantId, hall.Id, hall.Name, hall.Capacity, DateTimeOffset.UtcNow));
        return hall;
    }

    public void Update(string name, int capacity, string? equipment, string? photoUrl)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("schedule.hall_name_required");
        if (name.Length > 120)
            throw new InvalidOperationException("schedule.hall_name_too_long");
        if (capacity <= 0)
            throw new InvalidOperationException("schedule.hall_capacity_invalid");

        Name = name.Trim();
        Capacity = capacity;
        Equipment = equipment?.Trim();
        PhotoUrl = photoUrl?.Trim();
        _domainEvents.Add(new HallUpdated(TenantId, Id, Name, Capacity, DateTimeOffset.UtcNow));
    }
}
