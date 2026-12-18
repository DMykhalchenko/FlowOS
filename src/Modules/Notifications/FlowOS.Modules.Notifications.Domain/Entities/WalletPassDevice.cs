// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Entities;

// One device that asked to be told when a pass changes (Apple's update web service, D26-K9): the device library identifier and the push token it gave.
public sealed class WalletPassDevice
{
    public string DeviceLibraryId { get; private set; } = string.Empty;
    public string PushToken { get; private set; } = string.Empty;
    public DateTimeOffset RegisteredAtUtc { get; private set; }

    // Required by EF Core.
    private WalletPassDevice() { }

    internal WalletPassDevice(string deviceLibraryId, string pushToken, DateTimeOffset now)
    {
        DeviceLibraryId = deviceLibraryId;
        PushToken = pushToken;
        RegisteredAtUtc = now;
    }

    internal void Refresh(string pushToken, DateTimeOffset now)
    {
        PushToken = pushToken;
        RegisteredAtUtc = now;
    }
}
