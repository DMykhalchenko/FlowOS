// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;

namespace FlowOS.Tests.Component;

// The roster of a class that has no studio, for the teacher who owns it — a test sets the answer; the default is null, which is what anyone but the owner gets.
internal sealed class FakeOwnClassRosterClient(ClassRosterView? answer = null) : IOwnClassRosterClient
{
    public int Calls { get; private set; }

    public ClassRosterView? Answer => answer;

    public Task<ClassRosterView?> GetAsync(Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(answer);
    }
}
