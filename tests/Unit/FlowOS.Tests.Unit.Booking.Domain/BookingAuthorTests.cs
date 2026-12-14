// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #12829
public sealed class BookingAuthorTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2030, 1, 5, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddDays(2);

    [Fact]
    public void WalkIn_IsTheHosts() =>
        Assert.Equal(BookingAuthor.Host, BookingAggregate.CreateForWalkIn(Tenant, new ClientId(Guid.NewGuid()), SlotId.New(), false, false, true, Now).Author);

    [Fact]
    public void Invitation_IsTheHosts() =>
        Assert.Equal(BookingAuthor.Host, BookingAggregate.InviteStudent(
            PlatformActorId.New(), PlatformActorId.New(), Tenant, SlotId.New(), true, false, true, Start, Now, Start.AddHours(-24)).Author);

    [Fact]
    public void TransferProposal_IsTheHosts() =>
        Assert.Equal(BookingAuthor.Host, BookingAggregate.ProposeTransfer(
            PlatformActorId.New(), PlatformActorId.New(), BookingSubject.OfActor(PlatformActorId.New()), BookingId.New(), Start, Tenant, SlotId.New(), false, true, Start.AddDays(1), Now).Author);

    [Fact]
    public void NobodyStated_ReadsAsUnknown() =>
        Assert.Equal(BookingAuthor.Unknown, BookingAggregate.Create(Tenant, new ClientId(Guid.NewGuid()), SlotId.New(), false, false, true, Start, Now).Author);
}
