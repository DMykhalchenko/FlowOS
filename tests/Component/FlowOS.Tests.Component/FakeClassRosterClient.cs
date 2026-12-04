// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;

namespace FlowOS.Tests.Component;

// The roster the roster client composed for one viewer and one class — a test sets the answer; the default is null, which is what anyone but the class's leader or its space's host gets.
// The contact of an opened row (#12188) is `contact`, the same for every booking; null is what a viewer who is not the space's host gets.
internal sealed class FakeClassRosterClient(ClassRosterView? answer = null, ClassRosterContact? contact = null) : IClassRosterClient
{
    public int Calls { get; private set; }

    public List<Guid> ContactAsks { get; } = [];

    public Task<ClassRosterView?> GetAsync(Guid tenantId, Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(answer);
    }

    public Task<ClassRosterContact?> GetContactAsync(Guid tenantId, Guid slotId, Guid bookingId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        ContactAsks.Add(bookingId);
        return Task.FromResult(contact);
    }
}
