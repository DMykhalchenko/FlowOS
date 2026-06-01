using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Domain.Aggregates;

public sealed class Client : ITenantOwned
{
    private readonly List<object> _events = [];

    public ClientId Id { get; }
    public TenantId TenantId { get; }
    public string FirstName { get; private set; }
    public string LastName { get; private set; }
    // Normalized to lowercase — canonical identity key within tenant (INV-CRM-002).
    public string Email { get; private set; }
    public string? Phone { get; private set; }
    public ClientStatus Status { get; private set; } = ClientStatus.Active;

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    private Client(ClientId id, TenantId tenantId, string firstName, string lastName, string email, string? phone)
    {
        Id = id;
        TenantId = tenantId;
        FirstName = firstName;
        LastName = lastName;
        Email = email;
        Phone = phone;
    }

    public static Client Create(TenantId tenantId, string firstName, string lastName, string email, string? phone = null)
    {
        if (string.IsNullOrWhiteSpace(firstName))
            throw new InvalidOperationException("crm.client_name_required");
        if (string.IsNullOrWhiteSpace(lastName))
            throw new InvalidOperationException("crm.client_name_required");
        if (string.IsNullOrWhiteSpace(email))
            throw new InvalidOperationException("crm.client_email_required");

        var client = new Client(
            ClientId.New(),
            tenantId,
            firstName.Trim(),
            lastName.Trim(),
            email.Trim().ToLowerInvariant(),
            phone?.Trim());

        client._events.Add(new ClientCreated(
            client.TenantId,
            client.Id,
            client.FirstName,
            client.LastName,
            client.Email,
            DateTimeOffset.UtcNow));

        return client;
    }

    public void Inactivate()
    {
        if (Status == ClientStatus.Inactive)
            return;

        if (Status == ClientStatus.Blocked)
            throw new InvalidOperationException("crm.client_blocked");

        Status = ClientStatus.Inactive;
        _events.Add(new ClientInactivated(TenantId, Id, DateTimeOffset.UtcNow));
    }

    public void Block()
    {
        if (Status == ClientStatus.Blocked)
            return;

        Status = ClientStatus.Blocked;
    }
}
