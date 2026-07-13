using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.CRM;

public interface ICrmAdminClient
{
    Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken);
    // #2540 — the read behind the «Клієнти» feed cell: who JOINED in this window. Distinct from
    // SearchClientsAsync, which answers "does this name exist" and requires you to already know it.
    Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken);
    Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken);
    Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken);
}

public sealed class CrmAdminClient : ICrmAdminClient
{
    private readonly SearchClientsQueryHandler _search;
    private readonly GetClientQueryHandler _get;
    private readonly GetTenantClientsInWindowQueryHandler _joinedInWindow;
    private readonly CreateClientHandler _create;
    private readonly UpdateClientProfileHandler _update;
    private readonly InactivateClientHandler _inactivate;
    private readonly SetClientNoteHandler _setNote;
    private readonly GetClientMembershipsQueryHandler _memberships;
    private readonly GetClientBookingCountsQueryHandler _bookingCounts;
    private readonly GetClientBookingsQueryHandler _recentBookings;

    public CrmAdminClient(
        SearchClientsQueryHandler search,
        GetClientQueryHandler get,
        GetTenantClientsInWindowQueryHandler joinedInWindow,
        CreateClientHandler create,
        UpdateClientProfileHandler update,
        InactivateClientHandler inactivate,
        SetClientNoteHandler setNote,
        GetClientMembershipsQueryHandler memberships,
        GetClientBookingCountsQueryHandler bookingCounts,
        GetClientBookingsQueryHandler recentBookings)
    {
        _search = search;
        _get = get;
        _joinedInWindow = joinedInWindow;
        _create = create;
        _update = update;
        _inactivate = inactivate;
        _setNote = setNote;
        _memberships = memberships;
        _bookingCounts = bookingCounts;
        _recentBookings = recentBookings;
    }

    public Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
        => _search.HandleAsync(new SearchClientsQuery(tenantId, searchTerm, PageRequest.Of(page, pageSize)), cancellationToken);

    public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => _joinedInWindow.HandleAsync(new GetTenantClientsInWindowQuery(tenantId, from, to), cancellationToken);

    public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        => _get.HandleAsync(new GetClientQuery(tenantId, new ClientId(clientId)), cancellationToken);

    public async Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        var client = await _get.HandleAsync(new GetClientQuery(tenantId, new ClientId(clientId)), cancellationToken).ConfigureAwait(false);
        if (client is null) return null;

        var membershipsPage = await _memberships.HandleAsync(
            new GetClientMembershipsQuery(tenantId, new MembershipClientId(clientId), PageRequest.Of(1, 10)),
            cancellationToken).ConfigureAwait(false);

        var activeMembership = membershipsPage.Items
            .Where(m => m.Status == "Active")
            .OrderByDescending(m => m.ValidUntil)
            .FirstOrDefault()
            ?? membershipsPage.Items
                .OrderByDescending(m => m.ValidUntil)
                .FirstOrDefault();

        var counts = await _bookingCounts.HandleAsync(
            new GetClientBookingCountsQuery(tenantId, new BookingClientId(clientId)),
            cancellationToken).ConfigureAwait(false);

        var recentPage = await _recentBookings.HandleAsync(
            new GetClientBookingsQuery(tenantId, new BookingClientId(clientId), PageRequest.Of(1, 5)),
            cancellationToken).ConfigureAwait(false);

        DateTimeOffset? lastSeen = recentPage.Items.Count > 0
            ? recentPage.Items.Max(b => b.ConfirmedAtUtc ?? b.RequestedAtUtc)
            : null;

        return new ClientCardModel(
            client.Id,
            client.FirstName,
            client.LastName,
            client.Email,
            client.Phone,
            client.Status,
            client.IsErased,
            client.PrivateNote,
            counts.Total,
            counts.Confirmed,
            lastSeen,
            activeMembership,
            recentPage.Items);
    }

    public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
        => _create.HandleAsync(new CreateClientCommand(tenantId, firstName, lastName, email, phone, GdprConsentGiven: true), cancellationToken);

    public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
        => _update.HandleAsync(new UpdateClientProfileCommand(tenantId, new ClientId(clientId), firstName, lastName, email, phone), cancellationToken);

    public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        => _inactivate.HandleAsync(new InactivateClientCommand(tenantId, new ClientId(clientId)), cancellationToken);

    public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
        => _setNote.HandleAsync(new SetClientNoteCommand(tenantId, new ClientId(clientId), note), cancellationToken);
}
