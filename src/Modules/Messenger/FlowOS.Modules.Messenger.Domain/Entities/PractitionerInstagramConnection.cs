// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Domain.Events;

namespace FlowOS.Modules.Messenger.Domain.Entities;

// Meta v2 L1 (#10243, meta-integration-v2.md §3.1/§3.5) — a teacher's own Instagram professional account, confirmed through Instagram
// Login (no Facebook Page needed). It belongs to the PERSON, never to a space: a teacher's Instagram is theirs wherever they teach, so the
// aggregate is IPlatformOwned and carries no TenantId (DEC-011). A space's Page / Instagram stays MessengerPageConnection, ITenantOwned;
// the two never share data.
//
// What it holds is the CONFIRMATION — the Instagram user id and @username Instagram returned to this person's own consent — and nothing
// to act with: no token is kept, because L1 only shows the confirmed handle. Publishing (L5) asks for its own permission and its own consent.
//
// One per person (reconnecting updates it), and one live connection per Instagram account: a handle confirmed for one person cannot be
// confirmed for another while it is connected — the handler checks, a partial unique index holds it.
public sealed class PractitionerInstagramConnection : IPlatformOwned, IHasDomainEvents
{
    // The mapped widths, enforced here because the in-memory provider the tests run on ignores HasMaxLength (#5411).
    public const int InstagramUserIdMaxLength = 64;
    public const int UsernameMaxLength = 64;

    private readonly List<object> _domainEvents = [];

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    public Guid Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string InstagramUserId { get; private set; } = string.Empty;
    public string Username { get; private set; } = string.Empty;

    /// <summary>As Instagram names it (Business or Media_Creator); null when Instagram did not say.</summary>
    public string? AccountType { get; private set; }

    public PractitionerInstagramConnectionStatus Status { get; private set; }
    public DateTimeOffset ConnectedAtUtc { get; private set; }
    public DateTimeOffset? DisconnectedAtUtc { get; private set; }

    public bool IsConnected => Status == PractitionerInstagramConnectionStatus.Connected;

    private PractitionerInstagramConnection() { }

    public static PractitionerInstagramConnection Connect(
        PlatformActorId actorId, string instagramUserId, string username, string? accountType, DateTimeOffset now)
    {
        var connection = new PractitionerInstagramConnection { Id = Guid.NewGuid(), ActorId = actorId };
        connection.Apply(instagramUserId, username, accountType, now);
        return connection;
    }

    // The same effect as Connect on every mutable field, so the two cannot drift (#3064).
    public void Reconnect(string instagramUserId, string username, string? accountType, DateTimeOffset now)
        => Apply(instagramUserId, username, accountType, now);

    // #13761 — a disconnect erases what Instagram gave; the row stays, one per person, for the next connect.
    public void Disconnect(DateTimeOffset now)
    {
        if (!IsConnected)
            return;

        Status = PractitionerInstagramConnectionStatus.Disconnected;
        InstagramUserId = string.Empty;
        Username = string.Empty;
        AccountType = null;
        DisconnectedAtUtc = now;
        _domainEvents.Add(new PractitionerInstagramDisconnected(Id, ActorId, now));
    }

    private void Apply(string instagramUserId, string username, string? accountType, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(instagramUserId) || instagramUserId.Length > InstagramUserIdMaxLength)
            throw new InvalidOperationException("messenger.instagram.user_id_invalid");

        var handle = username?.Trim().TrimStart('@') ?? string.Empty;
        if (handle.Length == 0 || handle.Length > UsernameMaxLength)
            throw new InvalidOperationException("messenger.instagram.username_invalid");

        InstagramUserId = instagramUserId;
        Username = handle;
        AccountType = string.IsNullOrWhiteSpace(accountType) ? null : accountType;
        Status = PractitionerInstagramConnectionStatus.Connected;
        ConnectedAtUtc = now;
        DisconnectedAtUtc = null;
        _domainEvents.Add(new PractitionerInstagramConnected(Id, ActorId, now));
    }
}
