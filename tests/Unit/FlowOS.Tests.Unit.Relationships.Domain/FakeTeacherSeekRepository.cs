// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Relationships.Domain;

internal sealed class FakeTeacherSeekRepository : ITeacherSeekRepository
{
    private readonly List<TeacherSeekRequest> _requests = [];
    private readonly List<TeacherSeekResponse> _responses = [];
    private readonly HashSet<TeacherSeekRequestId> _lostRace = [];

    public IReadOnlyList<TeacherSeekRequest> Requests => _requests;
    public IReadOnlyList<TeacherSeekResponse> Responses => _responses;

    public void Seed(TeacherSeekRequest request) => _requests.Add(request);

    // Another writer resolved this request between the sweep's read and its write.
    public void LoseRaceOn(TeacherSeekRequestId id) => _lostRace.Add(id);

    public Task<TeacherSeekRequest?> FindRequestAsync(TenantId tenantId, TeacherSeekRequestId id, CancellationToken cancellationToken)
        => Task.FromResult(_requests.FirstOrDefault(r => r.TenantId == tenantId && r.Id == id));

    public Task<TeacherSeekRequest?> FindRequestForAnswerAsync(TeacherSeekRequestId id, CancellationToken cancellationToken)
        => Task.FromResult(_requests.FirstOrDefault(r => r.Id == id));

    public Task<TeacherSeekRequest?> FindOpenAsync(TenantId tenantId, string discipline, CancellationToken cancellationToken)
        => Task.FromResult(_requests.FirstOrDefault(r =>
            r.TenantId == tenantId && r.Discipline == discipline && r.Status == TeacherSeekRequestStatus.Open));

    public Task<IReadOnlyList<TeacherSeekRequest>> GetOpenOfSpaceAsync(TenantId tenantId, DateTimeOffset now, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<TeacherSeekRequest>>(
            [.. _requests.Where(r => r.TenantId == tenantId && r.IsOpenAt(now)).OrderByDescending(r => r.PublishedAtUtc)]);

    public Task<TeacherSeekResponse?> FindResponseAsync(TeacherSeekRequestId requestId, PlatformActorId teacher, CancellationToken cancellationToken)
        => Task.FromResult(_responses.FirstOrDefault(r => r.RequestId == requestId && r.TeacherId == teacher));

    public Task<IReadOnlyList<PlatformActorId>> GetRespondersAsync(TenantId tenantId, TeacherSeekRequestId requestId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<PlatformActorId>>(
            [.. _responses.Where(r => r.TenantId == tenantId && r.RequestId == requestId && r.Kind == TeacherSeekResponseKind.Responded).OrderBy(r => r.AtUtc).Select(r => r.TeacherId)]);

    public Task<IReadOnlyList<TeacherSeekRequest>> GetRespondedRequestsAsync(TenantId tenantId, PlatformActorId teacher, CancellationToken cancellationToken)
    {
        var answered = _responses.Where(r => r.TenantId == tenantId && r.TeacherId == teacher && r.Kind == TeacherSeekResponseKind.Responded).Select(r => r.RequestId).ToHashSet();
        return Task.FromResult<IReadOnlyList<TeacherSeekRequest>>([.. _requests.Where(q => answered.Contains(q.Id)).OrderBy(q => q.PublishedAtUtc)]);
    }

    public Task AddAsync(TeacherSeekRequest request, CancellationToken cancellationToken)
    {
        _requests.Add(request);
        return Task.CompletedTask;
    }

    public Task AddAsync(TeacherSeekResponse response, CancellationToken cancellationToken)
    {
        _responses.Add(response);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TeacherSeekRequest>> GetOpenAtAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<TeacherSeekRequest>>([.. _requests.Where(r => r.IsOpenAt(now)).OrderBy(r => r.PublishedAtUtc)]);

    public Task<IReadOnlyList<TeacherSeekRequest>> GetOpenDueAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<TeacherSeekRequest>>(
            [.. _requests.Where(r => r.Status == TeacherSeekRequestStatus.Open && r.ExpiresAtUtc <= now).OrderBy(r => r.ExpiresAtUtc).Take(batchSize)]);

    public Task<bool> TrySaveConcurrentlyAsync(TeacherSeekRequest request, CancellationToken cancellationToken)
        => Task.FromResult(!_lostRace.Contains(request.Id));

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
