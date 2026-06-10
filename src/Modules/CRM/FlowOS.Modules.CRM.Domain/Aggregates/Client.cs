using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.CRM.Domain.ValueObjects;
// Aliased: the aggregate exposes a string `Email` property that would shadow the VO type name.
using ContactEmail = FlowOS.BuildingBlocks.Domain.Contact.Email;

namespace FlowOS.Modules.CRM.Domain.Aggregates;

public sealed class Client : ITenantOwned
{
    private readonly List<object> _events = [];

    public ClientId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    // Normalized to lowercase — canonical identity key within tenant (INV-CRM-002).
    public string Email { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public ClientStatus Status { get; private set; } = ClientStatus.Active;
    public bool GdprConsentGiven { get; private set; }
    public DateTimeOffset? GdprConsentAt { get; private set; }
    public bool IsErased { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    // Required by EF Core for materialization.
    private Client() { }

    private Client(ClientId id, TenantId tenantId, string firstName, string lastName, string email, string? phone)
    {
        Id = id;
        TenantId = tenantId;
        FirstName = firstName;
        LastName = lastName;
        Email = email;
        Phone = phone;
    }

    public static Client Create(
        TenantId tenantId,
        string firstName,
        string lastName,
        string email,
        string? phone = null,
        bool gdprConsentGiven = false)
    {
        if (string.IsNullOrWhiteSpace(firstName))
            throw new InvalidOperationException("crm.client_name_required");
        if (string.IsNullOrWhiteSpace(lastName))
            throw new InvalidOperationException("crm.client_name_required");
        if (string.IsNullOrWhiteSpace(email))
            throw new InvalidOperationException("crm.client_email_required");
        if (!ContactEmail.TryCreate(email, out var parsedEmail))
            throw new InvalidOperationException("crm.client_email_invalid");
        if (!gdprConsentGiven)
            throw new InvalidOperationException("crm.gdpr_consent_required");

        var client = new Client(
            ClientId.New(),
            tenantId,
            firstName.Trim(),
            lastName.Trim(),
            parsedEmail.Value,
            NormalizePhone(phone))
        {
            GdprConsentGiven = true,
            GdprConsentAt = DateTimeOffset.UtcNow
        };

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

    public void UpdateProfile(string firstName, string lastName, string email, string? phone)
    {
        if (IsErased)
            throw new InvalidOperationException("crm.client_erased");
        if (string.IsNullOrWhiteSpace(firstName))
            throw new InvalidOperationException("crm.client_name_required");
        if (string.IsNullOrWhiteSpace(lastName))
            throw new InvalidOperationException("crm.client_name_required");
        if (string.IsNullOrWhiteSpace(email))
            throw new InvalidOperationException("crm.client_email_required");
        if (!ContactEmail.TryCreate(email, out var parsedEmail))
            throw new InvalidOperationException("crm.client_email_invalid");

        FirstName = firstName.Trim();
        LastName = lastName.Trim();
        Email = parsedEmail.Value;
        Phone = NormalizePhone(phone);
    }

    // Optional contact phone: blank → null; otherwise validated/normalized via the shared VO.
    private static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return null;
        if (!PhoneNumber.TryCreate(phone, out var parsed))
            throw new InvalidOperationException("crm.client_phone_invalid");

        return parsed.Value;
    }

    public void Block()
    {
        if (Status == ClientStatus.Blocked)
            return;

        Status = ClientStatus.Blocked;
    }

    public void Erase(DateTimeOffset now)
    {
        if (IsErased)
            return;

        FirstName = "[erased]";
        LastName = "[erased]";
        Email = "erased@flowos.invalid";
        Phone = null;
        IsErased = true;
        _events.Add(new ClientDataErased(TenantId, Id, now));
    }
}
