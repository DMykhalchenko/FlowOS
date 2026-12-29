// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

internal sealed record AfterBookingFacts(
    Guid ActorId,
    bool Confidential,
    bool OwnedByActor,
    IReadOnlyList<(string Key, string Name)> Disciplines,
    IReadOnlyList<string> Studied,
    (Guid Id, string Name)? Teacher,
    bool BookedWithTeacher,
    bool FollowsTeacher,
    (Guid Id, string Name)? Space,
    bool BookedInSpace,
    bool FollowsSpace,
    IReadOnlySet<(AfterBookingRowKind Kind, Guid Id)> Asked);
