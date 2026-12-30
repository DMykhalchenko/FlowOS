// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Infrastructure.PlatformAdmin;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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

        services.AddDbContext<GamificationDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<IAchievementRepository, AchievementRepository>();
        services.AddScoped<UnlockAchievementHandler>();

        services.AddScoped<IPointTransactionRepository, PointTransactionRepository>();
        services.AddScoped<IRewardRepository, RewardRepository>();
        services.AddScoped<IRewardGrantRepository, RewardGrantRepository>();
        services.AddScoped<AwardPointsHandler>();
        services.AddScoped<DefineRewardHandler>();
        services.AddScoped<GrantRewardHandler>();
        services.AddScoped<GetClientPointBalanceQueryHandler>();
        services.AddScoped<GetTenantRewardsQueryHandler>();

        // #6571 — what a learning plan's triggers give, decided behind IRewardRuleSource, and the reversal of an enrollment's
        // points when it is withdrawn. #7397 — the source reads the owner's own rules (the defaults only for an owner who never
        // made one for the trigger), and the owner creates, edits and deactivates them.
        services.AddScoped<IRewardRuleRepository, RewardRuleRepository>();
        services.AddScoped<DefaultRewardRuleSource>();
        services.AddScoped<IRewardRuleSource, OwnerRewardRuleSource>();
        services.AddScoped<CreateRewardRuleHandler>();
        services.AddScoped<UpdateRewardRuleHandler>();
        services.AddScoped<DeactivateRewardRuleHandler>();
        services.AddScoped<GetOwnerRewardRulesQueryHandler>();
        services.AddScoped<CountOwnerRewardsIssuedQueryHandler>();
        services.AddScoped<GrantRuleBadgeHandler>();
        services.AddScoped<GrantRuleFreeClassHandler>();
        services.AddScoped<GrantRuleDiscountHandler>();
        services.AddScoped<RuleRewardGiver>();
        services.AddScoped<AwardForLearningPlanHandler>();
        services.AddScoped<ReverseLearningPlanAwardsHandler>();

        // #7398 — the attended-visit ledger, reconciled to every sealed class, and the «N attendances» rules it counts for.
        services.AddScoped<IAttendedVisitRepository, AttendedVisitRepository>();
        services.AddScoped<ReconcileAttendedVisitsHandler>();
        // #10291 (DEC-404) — the replay of the visits of classes sealed before the live consumer; records visits, grants nothing.
        services.AddScoped<RecordAttendedVisitHistoryHandler>();
        // #7335 — one person's «Навчання» read: the streak of weeks and the badges earned and not earned.
        services.AddScoped<GetAchievementsOverviewQueryHandler>();
        services.AddScoped<GetClassCreditQueryHandler>();
        services.TryAddSingleton(TimeProvider.System);

        // DEC-137 §4 — the account merge's step and the emptiness probe for the person references this module holds.
        services.AddScoped<MoveGamificationOnMergeHandler>();
        services.AddScoped<IGamificationClientMergeStore, GamificationClientMergeStore>();
        services.AddScoped<MoveGamificationOnClientsMergedHandler>();
        services.AddScoped<IEmptinessProbe, GamificationActorEmptinessProbe>();

        return services;
    }
}
