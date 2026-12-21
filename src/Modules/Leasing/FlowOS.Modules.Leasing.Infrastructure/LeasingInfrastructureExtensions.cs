// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Modules.Leasing.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Leasing.Infrastructure;

public static class LeasingInfrastructureExtensions
{
    public static IServiceCollection AddLeasingModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Leasing")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Leasing' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<LeasingDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<IRentChargeRepository, RentChargeRepository>();
        services.AddScoped<IHostLeaseRepository, HostLeaseRepository>();
        services.AddScoped<IRentalTermsRepository, RentalTermsRepository>();
        services.AddScoped<SetRentalTermsHandler>();
        services.AddScoped<GetRentalTermsHandler>();
        services.AddScoped<GetRentableHallQuotaHandler>();
        services.AddScoped<FlowOS.Modules.Leasing.Application.PlatformAdmin.GetStudioRentableHallsForOperatorHandler>();
        services.AddScoped<GetNewSpaceRentableHallQuotaHandler>();
        services.AddScoped<CheckNewHallRentalTermsHandler>();
        services.AddScoped<GetRentableHallIdsHandler>();
        services.AddScoped<IHallRentalRequestRepository, HallRentalRequestRepository>();
        services.AddScoped<IHallRentalRequestHallLookup, HallRentalRequestHallLookup>();
        services.AddScoped<RequestHallRentalHandler>();
        services.AddScoped<ConfirmHallRentalHandler>();
        services.AddScoped<DeclineHallRentalHandler>();
        services.AddScoped<CancelHallRentalHandler>();
        services.AddScoped<IHallSeekRepository, HallSeekRequestRepository>();
        services.AddScoped<ExpireHallSeekRequestsHandler>();
        services.AddScoped<CloseHallSeekRequestOnRentalHandler>();
        services.AddScoped<ReopenHallSeekRequestOnRefusalHandler>();
        services.AddScoped<PublishHallSeekRequestHandler>();
        services.AddScoped<WithdrawHallSeekRequestHandler>();
        services.AddScoped<RenewHallSeekRequestHandler>();
        services.AddScoped<GetOwnHallSeekRequestHandler>();
        services.AddScoped<ListOpenHallSeekRequestsInCitiesHandler>();
        services.AddScoped<IHallSeekOfferRepository, HallSeekOfferRepository>();
        services.AddScoped<OfferHallToSeekRequestHandler>();
        services.AddScoped<BookHallSeekOfferHandler>();
        services.AddScoped<DeclineHallSeekOfferHandler>();
        services.AddScoped<ListHallSeekOffersForHostHandler>();
        services.AddScoped<ListDeclinedHallSeekRequestsForHostHandler>();
        services.AddScoped<ListHallSeeksClosedElsewhereHandler>();
        services.AddScoped<IEmptinessProbe, HallSeekRequestEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, HallSeekOfferEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, HallSeekNoticeEmptinessProbe>();
        services.AddScoped<IHallSeekNoticeRepository, HallSeekNoticeRepository>();
        services.AddScoped<TellHallSeekHallAvailableHandler>();
        services.AddScoped<IEmptinessProbe, HostLeaseEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, HallRentalRequestEmptinessProbe>();
        services.AddScoped<ProposeHostLeaseHandler>();
        services.AddScoped<AcceptHostLeaseHandler>();
        services.AddScoped<DeclineHostLeaseHandler>();
        services.AddScoped<WithdrawHostLeaseHandler>();
        services.AddScoped<EndHostLeaseHandler>();
        services.AddScoped<RecordRentChargeHandler>();
        services.AddScoped<SettleRentChargeHandler>();
        services.AddScoped<WaiveRentChargeHandler>();
        services.AddScoped<CancelRentChargeHandler>();
        services.AddScoped<MarkRentChargeLateCancelledHandler>();
        services.AddScoped<ListRentChargesForLandlordHandler>();
        services.AddScoped<SumRentSettledForLandlordHandler>();
        services.AddScoped<ListOfferedHallsHandler>();

        return services;
    }
}
