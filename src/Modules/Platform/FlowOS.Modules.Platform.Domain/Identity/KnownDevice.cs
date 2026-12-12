// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Identity;

// #12717 / DEC-295 + DEC-337 item 5 — one device a person has signed in from, known by a random id the browser carries in a long-lived
// cookie. A sign-in from a device with no row here is a NEW sign-in; the person is told, and the row is made.
//
// Platform-owned (IPlatformOwned): a person has no tenant. What is stored is the least that answers «is this device known» and «what
// would a list of devices show» (D33-K5, deferred) — the hash of the id, «browser · OS», the way of signing in, first and last seen.
// No IP and no city: the IP stays only on the fly for rate limits, as before.
//
// The id itself is never stored: the cookie holds it, this row holds its SHA-256, so a read of the table cannot be replayed as a mark.
public sealed class KnownDevice : IPlatformOwned
{
    public const int MaxLabelLength = 128;

    public const int DeviceHashLength = 64;

    // DEC-337 item 5: a record is deleted this long after last_seen.
    public static readonly TimeSpan Retention = TimeSpan.FromDays(90);

    public Guid Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string DeviceHash { get; private set; } = string.Empty;
    public string Label { get; private set; } = string.Empty;
    public SignInWay Way { get; private set; }
    public DateTimeOffset FirstSeenAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }

    private KnownDevice() { }

    public static string HashOf(string deviceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(deviceId))).ToLowerInvariant();
    }

    public static KnownDevice Register(PlatformActorId actorId, string deviceId, string label, SignInWay way, DateTimeOffset now)
        => new()
        {
            Id = Guid.NewGuid(),
            ActorId = actorId,
            DeviceHash = HashOf(deviceId),
            Label = Clamp(label),
            Way = way,
            FirstSeenAt = now,
            LastSeenAt = now,
        };

    // A repeat sign-in from the same device moves last_seen on, and keeps the latest label and way — the browser updates itself.
    public void Touch(string label, SignInWay way, DateTimeOffset now)
    {
        if (now > LastSeenAt)
            LastSeenAt = now;

        Label = Clamp(label);
        Way = way;
    }

    public bool IsExpired(DateTimeOffset now) => LastSeenAt + Retention <= now;

    private static string Clamp(string label)
    {
        var trimmed = label?.Trim() ?? string.Empty;
        return trimmed.Length > MaxLabelLength ? trimmed[..MaxLabelLength] : trimmed;
    }
}
