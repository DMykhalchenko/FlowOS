// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Application.Quotas;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Shop.Infrastructure;

public static class ShopInfrastructureExtensions
{
    public static IServiceCollection AddShopInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Shop")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Shop' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<ShopDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<ShopProductQuota>();
        services.AddScoped<CreateProductHandler>();
        services.AddScoped<MoveShopOrdersOnClientsMergedHandler>();
        services.AddScoped<UpdateProductHandler>();
        services.AddScoped<DiscontinueProductHandler>();
        services.AddScoped<SetProductAvailabilityHandler>();
        services.AddScoped<SetProductImageHandler>();
        services.AddScoped<ClearProductImageHandler>();
        services.AddScoped<PlaceOrderHandler>();
        services.AddScoped<CancelOrderHandler>();
        services.AddScoped<IssueOrderHandler>();
        services.AddScoped<ConfirmOrderHandler>();
        services.AddScoped<SetLowStockThresholdHandler>();
        services.AddScoped<GetTenantProductsQueryHandler>();
        services.AddScoped<GetAllTenantProductsQueryHandler>();
        services.AddScoped<GetPublicProductsQueryHandler>();
        services.AddScoped<GetTenantOrdersInWindowQueryHandler>();
        services.AddScoped<GetProductForEditHandler>();
        services.AddScoped<GetTenantOrdersQueryHandler>();

        return services;
    }
}
