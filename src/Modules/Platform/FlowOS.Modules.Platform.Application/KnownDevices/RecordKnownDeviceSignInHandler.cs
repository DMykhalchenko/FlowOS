// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.KnownDevices;

/// <param name="DeviceId">What the browser's «known device» cookie held, or null when it carried none.</param>
public sealed record RecordKnownDeviceSignInCommand(PlatformActorId ActorId, string? DeviceId, string Label, SignInWay Way);

/// <param name="DeviceId">The id the cookie must hold from now on — the presented one when it was usable, a new one otherwise.</param>
/// <param name="IsNew">The sign-in was from a device the account had not been seen on, while it had others on record; the event rides with the row.</param>
public sealed record RecordKnownDeviceSignInResult(string DeviceId, bool IsNew);

// #12717 / DEC-337 item 5 — what a successful sign-in does about the device it came from:
//  - the cookie names a device on record for this account: last_seen moves on, nothing is said;
//  - otherwise the device is recorded under the presented id when it is well-formed (a browser switching between two accounts must not read as a new device
//    every time) or a fresh one; and the person is told only when the account already had other devices — the first sign-in after registration, and the first
//    one after every record aged out, have nothing to compare with.
public sealed class RecordKnownDeviceSignInHandler(IKnownDeviceRepository repository, TimeProvider clock)
{
    public async Task<RecordKnownDeviceSignInResult> HandleAsync(RecordKnownDeviceSignInCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var presented = KnownDevice.IsWellFormedDeviceId(command.DeviceId) ? command.DeviceId : null;

        if (presented is not null
            && await repository.FindAsync(command.ActorId, KnownDevice.HashOf(presented), cancellationToken).ConfigureAwait(false) is { } known)
        {
            known.Touch(command.Label, command.Way, now);
            await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new RecordKnownDeviceSignInResult(presented, IsNew: false);
        }

        var deviceId = presented ?? KnownDevice.NewDeviceId();
        var first = !await repository.AnyAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        var device = first
            ? KnownDevice.Register(command.ActorId, deviceId, command.Label, command.Way, now)
            : KnownDevice.RegisterNewDevice(command.ActorId, deviceId, command.Label, command.Way, now);

        await repository.AddAsync(device, cancellationToken).ConfigureAwait(false);
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new RecordKnownDeviceSignInResult(deviceId, IsNew: !first);
    }
}
