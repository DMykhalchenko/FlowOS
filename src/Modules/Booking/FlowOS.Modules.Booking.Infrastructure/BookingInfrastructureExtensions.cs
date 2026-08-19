// SPDX-License-Identifier: Apache-2.0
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
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<IBookingRepository, BookingRepository>();
        services.AddScoped<IWaitlistRepository, WaitlistRepository>();
        services.AddScoped<CreateBookingHandler>();
        services.AddScoped<CancelBookingHandler>();
        services.AddScoped<GetClientBookingsQueryHandler>();
        services.AddScoped<GetTenantWaitlistInWindowQueryHandler>();
        services.AddScoped<GetTenantBookingsInWindowQueryHandler>();
        services.AddScoped<GetClientBookingsAcrossTenantsQueryHandler>();
        services.AddScoped<GetClientBookingCountsQueryHandler>();
        services.AddScoped<JoinWaitlistHandler>();
        services.AddScoped<LeaveWaitlistHandler>();
        services.AddScoped<PromoteFromWaitlistHandler>();
        services.AddScoped<ExpireWaitlistPromotionsHandler>();
        services.AddScoped<GetWaitlistPositionHandler>();
        services.AddScoped<GetClientWaitlistEntryHandler>();
        services.AddScoped<GetSlotWaitlistQueryHandler>();
        services.AddScoped<GetSlotBookingsQueryHandler>();
        services.AddScoped<GetBookingByIdQueryHandler>();

        return services;
    }
}
