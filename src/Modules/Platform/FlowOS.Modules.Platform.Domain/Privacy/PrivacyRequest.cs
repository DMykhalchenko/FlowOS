using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Platform.Domain.Privacy;

// A tracked, auditable record that an authenticated user requested an export or
// deletion of their own account data (#2144). Platform-scoped, not tenant-owned —
// the requester's account spans tenants (INV-PRIV-001, structural rule below).
public sealed class PrivacyRequest : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public PrivacyRequestId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public PrivacyRequestType RequestType { get; private set; }
    public PrivacyRequestStatus Status { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private PrivacyRequest() { }

    private PrivacyRequest(PrivacyRequestId id, PlatformActorId actorId, PrivacyRequestType requestType, DateTimeOffset now)
    {
        Id = id;
        ActorId = actorId;
        RequestType = requestType;
        Status = PrivacyRequestStatus.Requested;
        RequestedAtUtc = now;
    }

    // INV-PRIV-001 (at most one Requested request per (ActorId, RequestType)) is a
    // cross-row rule the aggregate cannot see on its own — enforced by the application
    // handler checking the repository before calling this factory, plus a DB-level
    // partial unique index as the hard backstop (mirrors ConnectPaymentProvider's shape).
    public static PrivacyRequest Request(PlatformActorId actorId, PrivacyRequestType requestType, DateTimeOffset now)
    {
        var request = new PrivacyRequest(PrivacyRequestId.New(), actorId, requestType, now);

        request._domainEvents.Add(requestType switch
        {
            PrivacyRequestType.DataExport => new DataExportRequested(actorId, request.Id, now),
            PrivacyRequestType.AccountDeletion => new AccountDeletionRequested(actorId, request.Id, now),
            _ => throw new InvalidOperationException("privacy.unknown_request_type"),
        });

        return request;
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
