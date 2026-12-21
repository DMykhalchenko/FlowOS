// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Booking.Infrastructure;

public static class BookingInfrastructureExtensions
{
    public static IServiceCollection AddBookingInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Booking")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Booking' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<BookingDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<IBookingRepository, BookingRepository>();
        services.AddScoped<IBookingSlotLookup, BookingSlotLookup>();
        services.AddScoped<IWaitlistRepository, WaitlistRepository>();
        services.AddScoped<CreateBookingHandler>();
        services.AddScoped<FlowOS.Modules.Booking.Application.PlatformAdmin.GetStudioBookingsOfClassesForOperatorHandler>();
        services.AddScoped<FlowOS.Modules.Booking.Application.PlatformAdmin.GetStudiosLastBookingForOperatorHandler>();
        services.AddScoped<CreateWalkInBookingHandler>();
        services.AddScoped<CancelWalkInBookingHandler>();
        // #5200 review: missing from this list entirely. VenuelessBookingEndpoints resolves this from
        // DI, and every existing test constructed it directly (`new CreateVenuelessBookingHandler(...)`),
        // bypassing registration — so nothing caught it. Minimal API's parameter-binding inference then
        // treats an unregistered complex-type parameter as the JSON request body instead of a service,
        // which is what surfaced this: an endpoint test exercising the real DI container failed
        // deserializing the handler itself as the body, not with a clean "not registered" error.
        services.AddScoped<CreateVenuelessBookingHandler>();
        services.AddScoped<CreateBookingForActorOnTenantSlotHandler>();
        // DEC-394 (#9279) — a teacher's invitation of a student to the teacher's own class, and the sweep that lapses an unanswered one.
        services.AddScoped<InviteStudentToClassHandler>();
        services.AddScoped<AcceptBookingInvitationHandler>();
        services.AddScoped<DeclineBookingInvitationHandler>();
        services.AddScoped<ExpireBookingInvitationsHandler>();
        services.AddScoped<ProposeBookingTransferHandler>();
        services.AddScoped<AcceptBookingTransferHandler>();
        services.AddScoped<DeclineBookingTransferHandler>();
        services.AddScoped<WithdrawBookingTransferHandler>();
        services.AddHeartbeatWorker<BookingInvitationExpiryWorker>("booking-invitation-expiry", BookingInvitationExpiryWorker.SweepInterval);
        services.AddScoped<CancelBookingHandler>();
        services.AddScoped<IssueBookingPersonalLinkHandler>();
        services.AddScoped<IssueBookingReturnKeyHandler>();
        services.AddScoped<ExchangeBookingReturnKeyHandler>();
        services.AddScoped<GetBookingByPersonalLinkHandler>();
        services.AddScoped<CancelBookingMovedOnlineHandler>();
        services.AddScoped<CancelBookingLeaderReplacedHandler>();
        services.AddScoped<CancelBookingBySpaceHandler>();
        // #7675 — the student's note for the class leader: set, read (leader only), erase.
        services.AddScoped<SetBookingStudentNoteHandler>();
        services.AddScoped<GetSlotStudentNotesHandler>();
        // #7674 — the Booking half of the leader's roster; Web composes names, role and «вперше».
        services.AddScoped<GetClassRosterHandler>();
        services.AddScoped<GetVenuelessClassRosterHandler>();
        services.AddScoped<EraseStudentNotesHandler>();
        services.AddScoped<CancelVenuelessBookingHandler>();
        services.AddScoped<CancelOwnVenuelessBookingHandler>();
        services.AddScoped<SetVenuelessBookingPaidOnSiteHandler>();
        services.AddScoped<ChooseBookingPayAtStudioHandler>();
        services.AddScoped<ChangeAttendanceModeHandler>();
        // #7368 — records an online join on the booking so OnlineJoined is published.
        services.AddScoped<MarkBookingOnlineJoinedHandler>();
        services.AddScoped<CancelBookingsForCancelledSlotHandler>();
        services.AddScoped<ChooseClassCancelOutcomesHandler>();
        services.AddScoped<CloseWaitlistForCancelledSlotHandler>();
        services.AddScoped<CloseQueuedEntryOnBookingHandler>();
        services.AddScoped<GetClientBookingsQueryHandler>();
        services.AddScoped<GetTenantWaitlistInWindowQueryHandler>();
        services.AddScoped<GetWaitlistForSlotsQueryHandler>();
        services.AddScoped<GetBookingsForSlotsQueryHandler>();
        services.AddScoped<GetClientBookingsAcrossTenantsQueryHandler>();
        services.AddScoped<GetClientBookingCountsQueryHandler>();
        services.AddScoped<GetFirstTouchBookingCountsQueryHandler>();
        services.AddScoped<CountPlatformBookingsHandler>();
        services.AddScoped<JoinWaitlistHandler>();
        services.AddScoped<LeaveWaitlistHandler>();
        services.AddScoped<PromoteFromWaitlistHandler>();
        services.AddScoped<ExpireWaitlistPromotionsHandler>();
        services.AddScoped<AcceptWaitlistPromotionHandler>();
        services.AddScoped<DeclineWaitlistPromotionHandler>();
        services.AddScoped<GetWaitlistPositionHandler>();
        services.AddScoped<GetClientWaitlistEntryHandler>();
        services.AddScoped<GetSlotWaitlistQueryHandler>();
        services.AddScoped<GetClientWaitlistPlacesAcrossTenantsQueryHandler>();
        services.AddScoped<GetSlotBookingsQueryHandler>();
        services.AddScoped<GetBookingByIdQueryHandler>();
        // #7249 — the booking widget's settings (ADR-0024).
        services.AddScoped<IBookingWidgetSettingsRepository, BookingWidgetSettingsRepository>();
        services.AddScoped<GetBookingWidgetSettingsQueryHandler>();
        services.AddScoped<FlowOS.Modules.Booking.Application.Quotas.WidgetSiteQuota>();
        services.AddScoped<UpdateBookingWidgetSettingsHandler>();
        // #6092, DEC-137 §4/§6 — the account-merge re-point step.
        services.AddScoped<MoveBookingSubjectsOnMergeHandler>();
        services.AddScoped<MoveBookingsOnClientsMergedHandler>();
        services.AddScoped<MoveWaitlistEntriesOnMergeHandler>();

        return services;
    }
}
