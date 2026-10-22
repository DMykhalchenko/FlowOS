// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Scheduling;

namespace FlowOS.Tests.Component;

// What EventAccess answered for one person and one class — a test sets the answer; the default is «nothing», which is what a person with no relation to the class gets.
internal sealed class FakeEventAccessClient(EventAccessResult? answer = null) : IEventAccessClient
{
    public int Calls { get; private set; }

    public Task<EventAccessResult> GetAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(answer ?? EventAccessResult.Nothing);
    }
}
