using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Relationships.Domain;

internal sealed class FakeContactRequestRepository : IContactRequestRepository
{
    private readonly List<ContactRequest> _rows = [];

    public IReadOnlyList<ContactRequest> Rows => _rows;
    public int SaveChangesCallCount { get; private set; }

    public void Seed(ContactRequest row) => _rows.Add(row);

    public Task<ContactRequest?> FindAsync(ContactRequestId id, CancellationToken cancellationToken)
        => Task.FromResult(_rows.FirstOrDefault(r => r.Id == id));

    public Task<bool> HasOpenAsync(ContactAskerRef asker, PlatformActorId student, CancellationToken cancellationToken)
        => Task.FromResult(_rows.Any(r => r.Asker == asker && r.StudentId == student && r.Status == ContactRequestStatus.Open));

    public Task<DateTimeOffset?> GetLastDeclinedAtAsync(ContactAskerRef asker, PlatformActorId student, CancellationToken cancellationToken)
        => Task.FromResult(_rows
            .Where(r => r.Asker == asker && r.StudentId == student && r.Status == ContactRequestStatus.Declined)
            .OrderByDescending(r => r.AnsweredAtUtc)
            .Select(r => r.AnsweredAtUtc)
            .FirstOrDefault());

    public Task<ContactRequest?> GetLatestForPairAsync(ContactAskerRef asker, PlatformActorId student, CancellationToken cancellationToken)
        => Task.FromResult(_rows.Where(r => r.Asker == asker && r.StudentId == student).OrderByDescending(r => r.RequestedAtUtc).FirstOrDefault());

    public Task<IReadOnlyList<ContactRequest>> GetOpenDueAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ContactRequest>>([.. _rows.Where(r => r.RequestedAtUtc <= now - ContactRequest.ExpiresAfter && r.Status == ContactRequestStatus.Open).OrderBy(r => r.RequestedAtUtc).Take(batchSize)]);

    // Rows whose id is listed lose the race: the person answered while the sweep held them.
    public HashSet<ContactRequestId> LoseRaceFor { get; } = [];

    public Task<bool> TrySaveConcurrentlyAsync(ContactRequest request, CancellationToken cancellationToken)
    {
        SaveChangesCallCount++;
        return Task.FromResult(!LoseRaceFor.Contains(request.Id));
    }

    public Task<IReadOnlyList<ContactRequest>> GetTrackedForRequesterAsync(PlatformActorId requester, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ContactRequest>>([.. _rows.Where(r => r.RequestedBy == requester)]);

    public Task AddAsync(ContactRequest request, CancellationToken cancellationToken)
    {
        _rows.Add(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }
}
