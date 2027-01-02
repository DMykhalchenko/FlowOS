// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Modules.Memberships.Infrastructure;

public static class MembershipsInfrastructureExtensions
{
    public static IServiceCollection AddMembershipsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Memberships")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Memberships' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<MembershipsDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        // DEC-417 (#9266) — the account merge's emptiness probe for a teacher's packages.
        services.AddScoped<IEmptinessProbe, PlatformAdmin.TeacherMembershipsEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, PlatformAdmin.MembershipGiftsEmptinessProbe>();
        // DEC-417 (#9266) — a teacher's own packages; the repository is registered with its handlers, whose first caller is the
        // «Мої учні» row (layer 4 of the stack) and the teacher's package form.
        services.AddScoped<ITeacherMembershipRepository, TeacherMembershipRepository>();
        services.AddScoped<MoveMembershipsOnClientsMergedHandler>();
        services.AddScoped<CreateTeacherMembershipPlanHandler>();
        services.AddScoped<UpdateTeacherMembershipPlanHandler>();
        services.AddScoped<SellTeacherMembershipHandler>();
        services.AddScoped<OrderTeacherGiftHandler>();
        services.AddScoped<GetTeacherGiftOrderHandler>();
        services.AddScoped<AcceptTeacherMembershipSaleHandler>();
        services.AddScoped<CancelTeacherMembershipSaleHandler>();
        services.AddScoped<GetAwaitingTeacherGiftOrdersHandler>();
        services.AddScoped<ConfirmTeacherGiftOrderHandler>();
        services.AddScoped<CancelTeacherGiftOrderHandler>();
        services.AddScoped<LapseTeacherGiftOrdersHandler>();
        services.AddScoped<ExpireTeacherGiftsHandler>();
        services.AddScoped<RefundTeacherGiftHandler>();
        services.AddScoped<GetTeacherOpenGiftsHandler>();
        services.AddScoped<ActivateTeacherMembershipGiftHandler>();
        services.AddScoped<GetTeacherGiftByCodeQueryHandler>();
        services.AddScoped<GetAwaitingTeacherSalesHandler>();
        services.AddScoped<RedeemTeacherMembershipVisitHandler>();
        services.AddScoped<GiveBackVisitHandler>();
        services.AddScoped<GetDrawnVisitsQueryHandler>();
        services.AddScoped<GetTeacherMembershipsForStudentsHandler>();
        services.AddScoped<GetTeacherMembershipPlansHandler>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IMembershipRepository, MembershipRepository>();
        services.AddScoped<IMembershipInviteRepository, Persistence.MembershipInviteRepository>();
        services.AddScoped<CreateMembershipInviteHandler>();
        services.AddScoped<AcceptMembershipInviteHandler>();
        services.AddScoped<RemoveMembershipMemberHandler>();
        services.AddScoped<AddMembershipMemberHandler>();
        services.AddScoped<AddMembershipChildHandler>();
        // #3731 — registered in the same commit as its first caller (the admin plan-management client),
        // per #3096's rule. MembershipPlan's commands/queries shipped in #3729 with nothing calling them.
        services.AddScoped<IMembershipPlanRepository, Persistence.MembershipPlanRepository>();
        services.AddScoped<CreateMembershipPlanHandler>();
        services.AddScoped<UpdateMembershipPlanHandler>();
        services.AddScoped<SetMembershipPlanActiveHandler>();
        services.AddScoped<GetMembershipPlansHandler>();
        services.AddScoped<GetActiveMembershipCountsByPlanHandler>();
        // #3738 — registered in the same change as its FIRST caller, per #3096's rule. It shipped
        // unregistered with #3734 because nothing consumed it yet; the membership-purchase cancellation
        // handlers are the first, and DI validation is what said so — the component tests inject
        // substitutes, so they were green while the container could not build the handler at all.
        services.AddScoped<IMembershipPurchaseRepository, MembershipPurchaseRepository>();
        services.AddScoped<IMembershipGiftRepository, Persistence.MembershipGiftRepository>();
        services.AddScoped<CreateMembershipHandler>();
        services.AddScoped<CreateOneClassMembershipForCancelledClassHandler>();
        services.AddScoped<CreateFreeClassMembershipFromRewardHandler>();
        services.AddScoped<UpdateMembershipHandler>();
        services.AddScoped<SuspendMembershipHandler>();
        services.AddScoped<ResumeMembershipHandler>();
        services.AddScoped<ExtendMembershipHandler>();
        services.AddScoped<IMembershipExtensionPaymentRepository, MembershipExtensionPaymentRepository>();
        services.AddScoped<RecordMembershipExtensionPaymentHandler>();
        services.AddScoped<ConsumeVisitHandler>();
        // DEC-420 (#10849) — called by the Web outbox handler for a late cancellation (LateCancelVisitOnBookingCancellationHandler).
        services.AddScoped<ConsumeLateCancelVisitHandler>();
        services.AddScoped<ConsumeTeacherLateCancelVisitHandler>();
        services.AddScoped<GetClientMembershipsQueryHandler>();
        // #3096 — registered in the SAME commit as its caller (`UsableMembershipLookup`), never before.
        //
        // #3093 deliberately left this line out: a handler registered with nothing calling it is the exact
        // defect that issue is about, and OrphanedHandlerGuard (#2559) exists to stop the twentieth
        // instance of it. Wiring it up "ready for later" would have made that fix an example of its own bug.
        services.AddScoped<GetUsableMembershipQueryHandler>();
        // #3802 — the plural primitive GetUsableMembershipQueryHandler now delegates to. Registered with a
        // caller in the same commit (#3096 rule): the CRM client card resolves it directly.
        services.AddScoped<GetUsableMembershipsQueryHandler>();
        services.AddScoped<GetUsableMembershipsForClientsQueryHandler>();
        services.AddScoped<GetTenantMembershipsInWindowQueryHandler>();
        services.AddScoped<GetExpiringMembershipsQueryHandler>();
        services.AddScoped<GetMembershipSalePriceQueryHandler>();
        services.AddScoped<GetMembershipForEditHandler>();
        services.AddScoped<GetActiveMembershipQueryHandler>();
        // #3741 — the storefront purchase page is the FIRST caller of all three, so all three are registered
        // here, in the commit that consumes them (#3096 rule). The first two shipped unregistered with
        // #3734/#3733: nothing had asked for them, and nothing said so, because the component tests inject
        // substitutes — a DI container that cannot build the handler is green all the way to production
        // (exactly what the #3738 note above records happening once already).
        services.AddScoped<RequestMembershipPurchaseHandler>();
        services.AddScoped<ActivateMembershipGiftHandler>();
        services.AddScoped<ExpireMembershipGiftsHandler>();
        services.AddScoped<GetMembershipPurchaseStateQueryHandler>();
        services.AddScoped<GetLatestMembershipPurchaseForPlanQueryHandler>();
        services.AddScoped<GetBuyerGiftPurchaseQueryHandler>();
        services.AddScoped<GetGiftByCodeQueryHandler>();
        services.AddScoped<GetBuyerGiftsQueryHandler>();
        services.AddScoped<GetPurchasedMembershipsQueryHandler>();
        services.AddScoped<GetUnactivatedGiftsQueryHandler>();
        services.AddScoped<GetMembershipsOfClientsQueryHandler>();
        services.AddScoped<GetTeacherMembershipsHeldQueryHandler>();
        services.AddScoped<MoveMembershipsOnMergeHandler>();
        services.AddScoped<EraseAccountGiftWordsHandler>();
        services.AddScoped<EraseSettledGiftWordsHandler>();
        services.AddScoped<EraseSettledTeacherGiftWordsHandler>();
        services.AddScoped<EraseClosedTeacherGiftOrderWordsHandler>();
        services.AddScoped<EraseCancelledGiftPurchaseWordsHandler>();
        services.AddScoped<GetReturnedGiftsQueryHandler>();

        return services;
    }
}
