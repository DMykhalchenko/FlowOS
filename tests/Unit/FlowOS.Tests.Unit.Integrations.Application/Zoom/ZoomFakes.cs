// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Domain.Zoom;

namespace FlowOS.Tests.Unit.Integrations.Application.Zoom;

internal sealed class FakeZoomConnectionRepository : IZoomConnectionRepository
{
    public List<ZoomConnection> Store { get; } = [];

    public Task<ZoomConnection?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => Task.FromResult(Store.FirstOrDefault(c => c.ActorId == actorId));

    public Task RemoveByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        Store.RemoveAll(c => c.ActorId == actorId);
        return Task.CompletedTask;
    }

    public Task AddAsync(ZoomConnection connection, CancellationToken cancellationToken)
    {
        Store.Add(connection);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

internal sealed class FakeZoomMeetingRequestRepository : IZoomMeetingRequestRepository
{
    public List<ZoomMeetingRequest> Store { get; } = [];

    public Task<ZoomMeetingRequest?> FindAsync(PlatformActorId actorId, Guid pendingSlotId, CancellationToken cancellationToken)
        => Task.FromResult(Store.FirstOrDefault(r => r.ActorId == actorId && r.PendingSlotId == pendingSlotId));

    public Task<ZoomMeetingRequest?> FindByMeetingIdAsync(long meetingId, CancellationToken cancellationToken)
        => Task.FromResult(Store.FirstOrDefault(r => r.MeetingId == meetingId));

    public Task RemoveAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        Store.RemoveAll(r => r.ActorId == actorId);
        return Task.CompletedTask;
    }

    public Task AddAsync(ZoomMeetingRequest request, CancellationToken cancellationToken)
    {
        if (Store.Any(r => r.ActorId == request.ActorId && r.PendingSlotId == request.PendingSlotId))
            throw new InvalidOperationException("duplicate key");

        Store.Add(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

internal sealed class FakeZoomParticipantEventRepository : IZoomParticipantEventRepository
{
    public List<ZoomParticipantEvent> Store { get; } = [];

    public Task<bool> TryAddAsync(ZoomParticipantEvent participantEvent, CancellationToken cancellationToken)
    {
        if (Store.Any(e => e.EventKey == participantEvent.EventKey))
            return Task.FromResult(false);

        Store.Add(participantEvent);
        return Task.FromResult(true);
    }

    public Task RemoveAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        Store.RemoveAll(e => e.ActorId == actorId);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

// Reversible and visibly not plaintext, so a test can tell a stored value from a raw token.
internal sealed class FakePersonEncryption : IPersonCredentialEncryptionService
{
    // The key ring was replaced or lost: nothing stored can be read any more.
    public bool Unreadable { get; set; }

    public string Encrypt(string plaintext, PlatformActorId actorId) => $"enc[{actorId.Value}]:{plaintext}";

    public string Decrypt(string ciphertext, PlatformActorId actorId)
    {
        if (Unreadable)
            throw new System.Security.Cryptography.CryptographicException("the payload was invalid");

        var prefix = $"enc[{actorId.Value}]:";
        return ciphertext.StartsWith(prefix, StringComparison.Ordinal)
            ? ciphertext[prefix.Length..]
            : throw new InvalidOperationException("wrong person");
    }
}

// Scripted Zoom: each call consumes the next scripted behaviour, defaulting to success. `OnCreate` runs INSIDE the call,
// which is how a test looks at what had been written before Zoom was reached.
internal sealed class FakeZoomApiClient : IZoomApiClient
{
    public int CreateCalls { get; private set; }
    public int DeleteCalls { get; private set; }
    public int ListCalls { get; private set; }
    public int RefreshCalls { get; private set; }
    public List<ZoomMeetingSpec> Specs { get; } = [];
    public List<long> Deleted { get; } = [];

    public Queue<ZoomApiException?> CreateScript { get; } = new();
    public ZoomApiException? RefreshFailure { get; set; }
    public ZoomApiException? ListFailure { get; set; }
    public ZoomApiException? DeleteFailure { get; set; }
    public List<ZoomListedMeeting> Upcoming { get; } = [];
    public Action<ZoomMeetingSpec>? OnCreate { get; set; }
    public ZoomAccount Account { get; set; } = new("zoom-user-1", 2);
    public int ExpiresInSeconds { get; set; } = 3600;

    public Task<ZoomTokens> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
        => Task.FromResult(new ZoomTokens($"access-{code}", $"refresh-{code}", ExpiresInSeconds));

    public Task<ZoomTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        RefreshCalls++;
        return RefreshFailure is null
            ? Task.FromResult(new ZoomTokens($"access-refreshed-{RefreshCalls}", $"refresh-refreshed-{RefreshCalls}", ExpiresInSeconds))
            : Task.FromException<ZoomTokens>(RefreshFailure);
    }

    public Task<ZoomAccount> GetAccountAsync(string accessToken, CancellationToken cancellationToken) => Task.FromResult(Account);

    public Task<ZoomMeeting> CreateMeetingAsync(string accessToken, ZoomMeetingSpec spec, CancellationToken cancellationToken)
    {
        CreateCalls++;
        Specs.Add(spec);
        OnCreate?.Invoke(spec);
        var failure = CreateScript.Count > 0 ? CreateScript.Dequeue() : null;
        return failure is null
            ? Task.FromResult(new ZoomMeeting(1000 + CreateCalls, $"https://example.com/j/{1000 + CreateCalls}"))
            : Task.FromException<ZoomMeeting>(failure);
    }

    public Task DeleteMeetingAsync(string accessToken, long meetingId, CancellationToken cancellationToken)
    {
        DeleteCalls++;
        if (DeleteFailure is not null)
            return Task.FromException(DeleteFailure);

        Deleted.Add(meetingId);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ZoomListedMeeting>> ListUpcomingMeetingsAsync(string accessToken, CancellationToken cancellationToken)
    {
        ListCalls++;
        return ListFailure is null
            ? Task.FromResult<IReadOnlyList<ZoomListedMeeting>>(Upcoming.ToList())
            : Task.FromException<IReadOnlyList<ZoomListedMeeting>>(ListFailure);
    }
}
