// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;
using FlowOS.Web.Integrations;

namespace FlowOS.Tests.Component;

// Zoom Z1 (#10373) — the page-level fake of IZoomClient: by default the release flag is off and nobody has a connection, which is what every settings and wizard test that does not
// care about Zoom needs. A test about Zoom registers its own after FlowOSTestContext.
internal sealed class FakeZoomClient(bool enabled = false, ZoomConnectionState? state = null) : IZoomClient
{
    public ZoomConnectionState State { get; private set; } = state ?? new ZoomConnectionState(ZoomConnectionStatus.Disconnected, null);
    public int Disconnects { get; private set; }

    public bool IsEnabled { get; } = enabled;

    public Task<ZoomConnectionState> GetConnectionAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(State);

    public Task<ZoomChoice> GetChoiceAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(ZoomChoice.Hidden);

    public Task<ZoomRoomResult> CreateAsync(PlatformActorId instructor, Guid pendingSlotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, string? classText, CancellationToken cancellationToken)
        => Task.FromResult(ZoomRoomResult.Fail(ZoomFailure.NotConnected));

    public Task DiscardAsync(PlatformActorId instructor, Guid pendingSlotId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task DisconnectAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        Disconnects++;
        State = new ZoomConnectionState(ZoomConnectionStatus.Disconnected, null);
        return Task.CompletedTask;
    }
}
