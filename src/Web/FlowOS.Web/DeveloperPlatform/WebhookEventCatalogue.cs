// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.DeveloperPlatform.Application.Webhooks;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Webhooks;

namespace FlowOS.Web.DeveloperPlatform;

// The v1 event surface (blueprint §2): an event reaches apps only by a row here. Rent charges, payments, trust,
// relationships, content and gamification have none, on purpose (DEC-367, DEC-094 rule 6).
public static class WebhookEventCatalogue
{
    public static readonly IReadOnlyList<(Type Event, AppScope Scope)> Events =
    [
        (typeof(FlowOS.Modules.Scheduling.Domain.Events.ScheduleCreated), AppScope.SchedulingRead),
        (typeof(FlowOS.Modules.Scheduling.Domain.Events.ScheduleUpdated), AppScope.SchedulingRead),
        (typeof(FlowOS.Modules.Scheduling.Domain.Events.SlotSeriesOpened), AppScope.SchedulingRead),
        (typeof(FlowOS.Modules.Scheduling.Domain.Events.SlotInstructorAssigned), AppScope.SchedulingRead),
        (typeof(FlowOS.Modules.Scheduling.Domain.Events.HallUpdated), AppScope.SchedulingRead),
        (typeof(FlowOS.Modules.Scheduling.Domain.Events.AvailabilityBlockRecorded), AppScope.SchedulingRead),
        (typeof(FlowOS.Modules.Booking.Domain.Events.BookingCreated), AppScope.BookingRead),
        (typeof(FlowOS.Modules.Booking.Domain.Events.BookingConfirmed), AppScope.BookingRead),
        (typeof(FlowOS.Modules.Booking.Domain.Events.BookingCancelled), AppScope.BookingRead),
        (typeof(FlowOS.Modules.Booking.Domain.Events.WaitlistEntryCreated), AppScope.BookingRead),
        (typeof(FlowOS.Modules.Booking.Domain.Events.WaitlistPromoted), AppScope.BookingRead),
        (typeof(FlowOS.Modules.Booking.Domain.Events.WaitlistPromotionExpired), AppScope.BookingRead),
        (typeof(FlowOS.Modules.Booking.Domain.Events.TrialClassClaimed), AppScope.BookingRead),
        (typeof(FlowOS.Modules.Memberships.Domain.Events.MembershipPurchaseRequested), AppScope.MembershipRead),
        (typeof(FlowOS.Modules.Memberships.Domain.Events.MembershipPurchaseCompleted), AppScope.MembershipRead),
        (typeof(FlowOS.Modules.Memberships.Domain.Events.MembershipPurchaseCancelled), AppScope.MembershipRead),
        (typeof(FlowOS.Modules.Memberships.Domain.Events.MembershipActivated), AppScope.MembershipRead),
        (typeof(FlowOS.Modules.Memberships.Domain.Events.MembershipSuspended), AppScope.MembershipRead),
        (typeof(FlowOS.Modules.Memberships.Domain.Events.MembershipPlanCreated), AppScope.MembershipRead),
        (typeof(FlowOS.Modules.Memberships.Domain.Events.MembershipPlanUpdated), AppScope.MembershipRead),
        (typeof(FlowOS.Modules.Memberships.Domain.Events.VisitConsumed), AppScope.MembershipRead),
        (typeof(FlowOS.Modules.Attendance.Domain.Events.AttendanceMarked), AppScope.AttendanceRead),
        (typeof(FlowOS.Modules.Attendance.Domain.Events.ParticipantMarkedPresent), AppScope.AttendanceRead),
        (typeof(FlowOS.Modules.Shop.Domain.Events.OrderPlaced), AppScope.ShopRead),
        (typeof(FlowOS.Modules.Shop.Domain.Events.OrderCancelled), AppScope.ShopRead),
        (typeof(FlowOS.Modules.Shop.Domain.Events.ProductCreated), AppScope.ShopRead),
        (typeof(FlowOS.Modules.Leasing.Domain.Events.HostLeaseProposed), AppScope.LeasingRead),
        (typeof(FlowOS.Modules.Leasing.Domain.Events.HostLeaseActivated), AppScope.LeasingRead),
        (typeof(FlowOS.Modules.Leasing.Domain.Events.HostLeaseEnded), AppScope.LeasingRead),
    ];

    public static IServiceCollection AddWebhookEventHandlers(this IServiceCollection services)
    {
        services.AddScoped<IWebhookEventFilter, RentedHallClassFilter>();
        foreach (var (type, scope) in Events)
        {
            services.AddScoped<IOutboxEventHandler>(provider => ActivatorUtilities.CreateInstance<EnqueueWebhookHandler>(
                provider, type.FullName!, type.Name, scope));
        }

        return services;
    }
}
