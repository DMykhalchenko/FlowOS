// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Aggregates;

// THE WALLET PASS OF ONE BOOKING (#10876, ADR-0030, D26-K9).
//
// It is IPlatformGlobal because neither other scope holds for every booking: a teacher-owned class has no studio, and a guest has no account
// (PlatformActorId). The booking reference is the only owner it has, so the pass lives and goes with its booking. It holds no name, price or
// payment status (D26-K7): what is printed on a pass is read from the booking when the pass is built.
//
// AuthToken is kept readable, not hashed: the pass file carries it and is written again on every update.
public sealed class WalletPass : IPlatformGlobal
{
    public const int SerialMaxLength = 64;
    public const int AuthTokenMaxLength = 64;
    public const int DeviceFieldMaxLength = 256;

    private readonly List<WalletPassDevice> _devices = [];

    public WalletPassId Id { get; private set; }
    public Guid BookingRef { get; private set; }
    public string Serial { get; private set; } = string.Empty;
    public string AuthToken { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    // The last time something printed on the pass changed; a platform slice reads it to answer «which passes changed since».
    public DateTimeOffset ChangedAtUtc { get; private set; }

    public IReadOnlyList<WalletPassDevice> Devices => _devices;

    // Required by EF Core.
    private WalletPass() { }

    public static WalletPass Issue(Guid bookingRef, DateTimeOffset now)
    {
        if (bookingRef == Guid.Empty)
            throw new ArgumentException("A pass needs a booking.", nameof(bookingRef));

        return new WalletPass
        {
            Id = WalletPassId.New(),
            BookingRef = bookingRef,
            Serial = Guid.NewGuid().ToString("N"),
            AuthToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            CreatedAtUtc = now,
            ChangedAtUtc = now,
        };
    }

    public bool Accepts(string authToken)
    {
        ArgumentNullException.ThrowIfNull(authToken);
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(AuthToken), Encoding.UTF8.GetBytes(authToken));
    }

    // Registering the same device again replaces its push token: the device is the key, the token rotates.
    public void RegisterDevice(string deviceLibraryId, string pushToken, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(deviceLibraryId) || string.IsNullOrWhiteSpace(pushToken)
            || deviceLibraryId.Length > DeviceFieldMaxLength || pushToken.Length > DeviceFieldMaxLength)
            throw new InvalidOperationException("wallet_pass.device_invalid");

        var existing = _devices.Find(d => d.DeviceLibraryId == deviceLibraryId);
        if (existing is null)
            _devices.Add(new WalletPassDevice(deviceLibraryId, pushToken, now));
        else
            existing.Refresh(pushToken, now);
    }

    public void UnregisterDevice(string deviceLibraryId) => _devices.RemoveAll(d => d.DeviceLibraryId == deviceLibraryId);

    // Never moves back: events are redelivered and arrive out of order.
    public void MarkChanged(DateTimeOffset occurredAtUtc)
    {
        if (occurredAtUtc > ChangedAtUtc)
            ChangedAtUtc = occurredAtUtc;
    }
}
