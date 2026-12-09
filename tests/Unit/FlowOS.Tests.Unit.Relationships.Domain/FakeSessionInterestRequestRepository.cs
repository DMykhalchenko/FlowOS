using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Relationships.Domain;

internal sealed class FakeSessionInterestRequestRepository : ISessionInterestRequestRepository
{
    private readonly List<SessionInterestRequest> _requests = [];

    public IReadOnlyList<SessionInterestRequest> Requests => _requests;
    public int SaveChangesCallCount { get; private set; }

    public void Seed(SessionInterestRequest request) => _requests.Add(request);

    public Task<SessionInterestRequest?> FindAsync(SessionInterestRequestId id, CancellationToken cancellationToken)
        => Task.FromResult(_requests.FirstOrDefault(r => r.Id == id));

    public Task<bool> HasOpenForWindowAsync(
        PlatformActorId student, PlatformActorId practitioner, RequestedWindow window, CancellationToken cancellationToken)
        => Task.FromResult(_requests.Any(r =>
            r.StudentId == student && r.PractitionerId == practitioner && r.Window == window && r.Status == RequestStatus.Open));

    public Task<int> CountOpenAsync(PlatformActorId student, PlatformActorId practitioner, CancellationToken cancellationToken)
        => Task.FromResult(_requests.Count(r =>
            r.StudentId == student && r.PractitionerId == practitioner && r.Status == RequestStatus.Open && r.AcknowledgedAtUtc is null));

    public Task<IReadOnlyList<SessionInterestRequest>> GetOpenForPractitionerAsync(PlatformActorId practitioner, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SessionInterestRequest>>(
            [.. _requests.Where(r => r.PractitionerId == practitioner && r.Status == RequestStatus.Open).OrderBy(r => r.Window?.StartsAt)]);

    public Task<IReadOnlyList<SessionInterestRequest>> GetForStudentAsync(PlatformActorId student, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SessionInterestRequest>>(
            [.. _requests.Where(r => r.StudentId == student && r.PractitionerId is not null && r.Window is not null).OrderByDescending(r => r.RequestedAtUtc)]);

    public Task<IReadOnlyList<SessionInterestRequest>> GetOpenOfStudentAsync(PlatformActorId student, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SessionInterestRequest>>(
            [.. _requests.Where(r => r.StudentId == student && r.Status == RequestStatus.Open).OrderBy(r => r.RequestedAtUtc)]);

    public Task<IReadOnlyList<SessionInterestRequest>> GetSeekOfStudentAsync(PlatformActorId student, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SessionInterestRequest>>(
            [.. _requests.Where(r => r.StudentId == student && r.Window is null && r.Status != RequestStatus.Withdrawn)
                .OrderByDescending(r => r.RequestedAtUtc).Take(SessionInterestRequest.MaxSeekListed)]);

    public Task AddAsync(SessionInterestRequest request, CancellationToken cancellationToken)
    {
        _requests.Add(request);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<SessionInterestRequest>> GetOpenDueAsync(
        DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SessionInterestRequest>>(
            [.. _requests.Where(r => r.IsDue(now)).OrderBy(r => r.ExpiresAtUtc).Take(batchSize)]);

    // Set by a test to simulate another writer having resolved the row first.
    public HashSet<SessionInterestRequestId> LoseTheRaceFor { get; } = [];

    public Task<bool> TrySaveConcurrentlyAsync(SessionInterestRequest request, CancellationToken cancellationToken)
    {
        SaveChangesCallCount++;
        return Task.FromResult(!LoseTheRaceFor.Contains(request.Id));
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }
}
