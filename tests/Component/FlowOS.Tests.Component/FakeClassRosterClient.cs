// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;

namespace FlowOS.Tests.Component;

// The roster the roster client composed for one viewer and one class — a test sets the answer; the default is null, which is what anyone but the class's leader or its space's host gets.
internal sealed class FakeClassRosterClient(ClassRosterView? answer = null) : IClassRosterClient
{
    public int Calls { get; private set; }

    public Task<ClassRosterView?> GetAsync(Guid tenantId, Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(answer);
    }
}
