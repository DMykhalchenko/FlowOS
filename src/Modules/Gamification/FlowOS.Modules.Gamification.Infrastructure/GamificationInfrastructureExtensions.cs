using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Gamification.Infrastructure;

public static class GamificationInfrastructureExtensions
{
    public static IServiceCollection AddGamificationInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Gamification")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Gamification' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<GamificationDbContext>(options => options.UseNpgsql(connectionString));

        services.AddScoped<IAchievementRepository, AchievementRepository>();
        services.AddScoped<UnlockAchievementHandler>();
        services.AddScoped<GetClientAchievementsQueryHandler>();

        return services;
    }
}
