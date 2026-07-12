using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Events;
using FlowOS.Modules.Telegram.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Telegram.Domain.Entities;

public sealed class TelegramIdentityBinding : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public TelegramBindingId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public long TelegramUserId { get; private set; }
    public long? TelegramChatId { get; private set; }
    public Guid? ClientId { get; private set; }
    public string? DisplayName { get; private set; }
    public string? LanguageCode { get; private set; }
    public TelegramBindingStatus Status { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? ActivatedAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public string? RevocationReason { get; private set; }
    public DateTimeOffset? LastSeenAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private TelegramIdentityBinding() { }

    private TelegramIdentityBinding(
        TelegramBindingId id,
        TenantId tenantId,
        long telegramUserId,
        long? telegramChatId,
        Guid? clientId,
        string? displayName,
        string? languageCode,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        TelegramUserId = telegramUserId;
        TelegramChatId = telegramChatId;
        ClientId = clientId;
        DisplayName = displayName;
        LanguageCode = languageCode;
        CreatedAtUtc = createdAtUtc;
        Status = clientId.HasValue ? TelegramBindingStatus.Active : TelegramBindingStatus.Pending;
    }

    public static TelegramIdentityBinding CreatePending(
        TenantId tenantId,
        long telegramUserId,
        long? telegramChatId,
        string? displayName,
        string? languageCode)
    {
        var binding = new TelegramIdentityBinding(
            TelegramBindingId.New(), tenantId, telegramUserId,
            telegramChatId, clientId: null, displayName, languageCode, DateTimeOffset.UtcNow);

        binding.AddEvent(new TelegramIdentityBindingCreated(
            tenantId, binding.Id, telegramUserId, DateTimeOffset.UtcNow));
        return binding;
    }

    public void Activate(Guid clientId)
    {
        if (Status == TelegramBindingStatus.Active)
            throw new InvalidOperationException("telegram.binding.already_active");

        if (Status == TelegramBindingStatus.Revoked)
            throw new InvalidOperationException("telegram.binding.revoked");

        ClientId = clientId;
        Status = TelegramBindingStatus.Active;
        ActivatedAtUtc = DateTimeOffset.UtcNow;
        AddEvent(new TelegramIdentityBindingActivated(
            TenantId, Id, TelegramUserId, clientId, DateTimeOffset.UtcNow));
    }

    public void Revoke(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status == TelegramBindingStatus.Revoked)
            return;

        Status = TelegramBindingStatus.Revoked;
        RevokedAtUtc = DateTimeOffset.UtcNow;
        RevocationReason = reason;
        AddEvent(new TelegramIdentityBindingRevoked(
            TenantId, Id, TelegramUserId, reason, DateTimeOffset.UtcNow));
    }

    public void UpdateLastSeen()
    {
        LastSeenAtUtc = DateTimeOffset.UtcNow;
    }

    public void ClearEvents() => _domainEvents.Clear();

    private void AddEvent(object @event) => _domainEvents.Add(@event);
}
