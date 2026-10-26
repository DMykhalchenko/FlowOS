// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

public enum BookingRouteKind
{
    Client = 0,
    Actor = 1,
}

// Where a booking of a slot goes, and under which tenant.
public readonly record struct BookingRoute(BookingRouteKind Kind, TenantId? TenantOfPlace);

// #7480 / DEC-276 item 3 — the one answer to «whose booking is it». The route follows the OWNER of the slot,
// not whether the slot happens to have a tenant (DEC-109: Owner and TenantId are independent):
//   studio owner        -> Client route, the studio's tenant (a CRM Client is resolved for it)
//   practitioner owner  -> Actor route; TenantOfPlace is the studio whose hall it is, or null when venue-less
// The per-call-point condition `slot.TenantId is null` this replaces answered a different question — where
// the class happens — and is what made a practitioner's class in a leased hall bookable only as a studio Client.
public static class BookingRouteSelector
{
    public static BookingRoute For(ScheduleSlot slot) => slot.Owner.Kind switch
    {
        SlotOwnerKind.Practitioner => new BookingRoute(BookingRouteKind.Actor, slot.TenantId),
        SlotOwnerKind.Studio => new BookingRoute(BookingRouteKind.Client, slot.TenantId),
        _ => throw new InvalidOperationException("schedule.slot_owner_unknown"),
    };
}
