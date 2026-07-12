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

    // Connecting again after disconnecting (#2570).
    //
    // `Activate` REFUSES a revoked binding — and rightly, for a binding the STUDIO cut off. But the only
    // revocation that exists today is the person disconnecting themselves from their own settings (there
    // is no studio-side revoke surface at all), and without this transition that control would be a trap:
    // disconnect once, and you could never receive anything again, because the row is Revoked forever and
    // `Activate` throws on it. A privacy control you cannot undo is not a control, it is a cliff.
    //
    // WHEN A STUDIO-SIDE BAN IS BUILT it must be a DISTINCT status, not this one — reusing Revoked for
    // both "I left" and "you were removed" would make this method quietly re-admit a banned person.
    //
    // #2591 — that safety no longer depends on remembering to update this method when Banned is added.
    // This is an ALLOW-LIST, not a deny-list: only the statuses named below may reconnect, and any status
    // this switch doesn't recognise — including a future Banned — is refused by the `default` arm, not
    // silently admitted. See TelegramIdentityBindingTests for the guard that pins this.
    public void Reconnect(Guid clientId)
    {
        switch (Status)
        {
            case TelegramBindingStatus.Pending:
            case TelegramBindingStatus.Revoked:
                break;
            case TelegramBindingStatus.Active:
                throw new InvalidOperationException("telegram.binding.already_active");
            default:
                throw new InvalidOperationException("telegram.binding.reconnect_not_allowed");
        }

        ClientId = clientId;
        Status = TelegramBindingStatus.Active;
        ActivatedAtUtc = DateTimeOffset.UtcNow;
        RevokedAtUtc = null;
        RevocationReason = null;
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
