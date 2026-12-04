using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Profile;

namespace FlowOS.Tests.Component;

// #5698 — shared test double for IPersonAvatarClient: a dictionary of actor id -> media ref, mirroring
// the real PersonAvatarClient.GetManyAsync contract (only actors WITH a face come back). Empty by
// default, so a fixture that doesn't care about faces gets the same "nobody has a photo" answer every
// FeedSource under test already treats as the ordinary case.
internal sealed class FakePersonAvatarClient(IReadOnlyDictionary<Guid, string>? faces = null) : IPersonAvatarClient
{
    private readonly IReadOnlyDictionary<Guid, string> _faces = faces ?? new Dictionary<Guid, string>();

    public Task<string?> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        Task.FromResult(_faces.GetValueOrDefault(actorId.Value));

    public Task<IReadOnlyDictionary<Guid, string>> GetManyAsync(IReadOnlyCollection<PlatformActorId> actorIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(
            _faces.Where(kv => actorIds.Any(a => a.Value == kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value));

    public string? LastSetContentType { get; private set; }
    public int ClearCalls { get; private set; }

    public Task<string?> SetAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken cancellationToken)
    {
        LastSetContentType = contentType;
        return Task.FromResult<string?>("avatar-new");
    }

    public Task ClearAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        ClearCalls++;
        return Task.CompletedTask;
    }
}
