// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Leasing;

namespace FlowOS.Tests.Component;

/// <summary>#7360 — the halls of the space, as the test sets them. The default in every test is a space with no halls, so a page that does not care meets no «Зали» switch.</summary>
internal sealed class FakeSpaceHallsClient(SpaceHallsOverview? overview = null, IReadOnlyList<HallRequestRow>? requests = null) : ISpaceHallsClient
{
    private IReadOnlyList<HallRequestRow> _requests = requests ?? [];

    public List<Guid> Confirmed { get; } = [];

    public List<Guid> Declined { get; } = [];

    /// <summary>What the next refusal does: nothing (the request leaves the list), or this failure (it stays).</summary>
    public Exception? DeclineFailure { get; set; }

    /// <summary>What the next confirmation does: nothing (the request leaves the list), or this refusal (it stays).</summary>
    public Exception? ConfirmFailure { get; set; }

    public int Loads { get; private set; }

    public TenantId? HasHallsAskedFor { get; private set; }

    public Exception? Failure { get; set; }

    public Task<bool> HasHallsAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        HasHallsAskedFor = tenant;
        return HasHallsCore(tenant, cancellationToken);
    }

    public Task<int> CountHallsAsync(TenantId tenant, CancellationToken cancellationToken)
        => Failure is null ? Task.FromResult(overview?.Halls.Count ?? 0) : Task.FromException<int>(Failure);

    private Task<bool> HasHallsCore(TenantId tenant, CancellationToken cancellationToken)
        => Failure is null ? Task.FromResult(overview is { Halls.Count: > 0 }) : Task.FromException<bool>(Failure);

    public Task<IReadOnlyList<HallRequestRow>> PendingRequestsAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(_requests);

    /// <summary>What the sheet of one request reads; null is a request that can no longer be confirmed.</summary>
    public HallRequestDetail? Detail { get; set; }

    public (TenantId Tenant, Guid RequestId)? DetailAskedFor { get; private set; }

    public Task<HallRequestDetail?> PendingRequestAsync(TenantId tenant, Guid requestId, CancellationToken cancellationToken)
    {
        DetailAskedFor = (tenant, requestId);
        return Failure is null ? Task.FromResult(Detail) : Task.FromException<HallRequestDetail?>(Failure);
    }

    public Task ConfirmAsync(TenantId tenant, Guid requestId, CancellationToken cancellationToken)
    {
        if (ConfirmFailure is not null)
            return Task.FromException(ConfirmFailure);

        Confirmed.Add(requestId);
        _requests = [.. _requests.Where(r => r.RequestId != requestId)];
        return Task.CompletedTask;
    }

    public Task DeclineAsync(TenantId tenant, Guid requestId, CancellationToken cancellationToken)
    {
        if (DeclineFailure is not null)
            return Task.FromException(DeclineFailure);

        Declined.Add(requestId);
        _requests = [.. _requests.Where(r => r.RequestId != requestId)];
        return Task.CompletedTask;
    }

    public Task<SpaceHallsOverview> GetAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        Loads++;
        return Failure is null ? Task.FromResult(overview ?? new SpaceHallsOverview([], [])) : Task.FromException<SpaceHallsOverview>(Failure);
    }
}
