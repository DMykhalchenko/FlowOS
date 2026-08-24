// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Signing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.BuildingBlocks.Infrastructure.Signing;

public static class PlatformSigningServiceCollectionExtensions
{
    public static IServiceCollection AddPlatformSigning(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PlatformSigningOptions>(configuration.GetSection("Trust:Signing"));
        services.AddSingleton<IExportSigner, EcdsaExportSigner>();
        return services;
    }
}
