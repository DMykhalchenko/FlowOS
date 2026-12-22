// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Aggregates;

// THE PUSH TOKEN OF ONE NATIVE-SHELL DEVICE (net11 3.7, #11872, ADR-0032).
//
// Keyed by the DEVICE SESSION the shell signed in with (<see cref="DeviceSessionId"/>), because that is the lifetime a token must have: ending the session ends the
// token. The id is a plain Guid, not a Platform type, since Notifications may not reference Platform; the person is carried beside it (IPlatformOwned, no tenant)
// so the sender can address «this person's devices» and account erasure can find them. The operating system rotates the token on its own, so the same session
// registers again and the row is REPLACED in place — one row per session, never a second.
//
// A caller's own mistakes (an empty id, an unknown provider, a blank or oversized token) are programmer errors, not domain errors with a key: the route of layer 2
// validates what a person's request can carry before it gets here (AGENTS.md → Development Rules, the #8701 exception).
//
// It is not the Web-Push subscription (PushSubscription): that one is a browser endpoint with keys, this one is an opaque FCM or APNs registration string.
public sealed class DevicePushToken : IPlatformOwned, IHasDomainEvents
{
    // The in-memory test provider ignores HasMaxLength, so the width lives here too (the PushSubscription pattern). FCM registration tokens are about 163 characters
    // and APNs ones 64 hex characters; the headroom is for the providers' own growth.
    public const int TokenMaxLength = 1024;

    private readonly List<object> _domainEvents = [];

    public DevicePushTokenId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public Guid DeviceSessionId { get; private set; }
    public DevicePushTokenProvider Provider { get; private set; }
    public string Token { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core.
    private DevicePushToken() { }

    public static DevicePushToken Register(
        PlatformActorId actorId, Guid deviceSessionId, DevicePushTokenProvider provider, string token, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(actorId.Value, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(deviceSessionId, Guid.Empty);

        var entry = new DevicePushToken
        {
            Id = DevicePushTokenId.New(),
            ActorId = actorId,
            DeviceSessionId = deviceSessionId,
            CreatedAtUtc = now,
        };
        entry.SetToken(provider, token, now);
        return entry;
    }

    // The system rotated the token (or the person moved the install to another provider): the one row is rewritten.
    public void Replace(DevicePushTokenProvider provider, string token, DateTimeOffset now) => SetToken(provider, token, now);

    private void SetToken(DevicePushTokenProvider provider, string token, DateTimeOffset now)
    {
        if (!Enum.IsDefined(provider))
            throw new ArgumentOutOfRangeException(nameof(provider));

        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(token.Length, TokenMaxLength);

        Provider = provider;
        Token = token;
        UpdatedAtUtc = now;
    }
}
