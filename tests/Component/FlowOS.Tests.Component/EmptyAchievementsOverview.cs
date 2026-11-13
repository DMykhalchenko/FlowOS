// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Web.Gamification;
using FlowOS.Web.LearningPaths;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #7358 — the «Навчання» cell renders LearningProgress under its plans; a test about the plans gets a person with no visits and no badges,
// so «Серія» and «Значки» stay out of the cell and its rows are what the test sees.
internal static class EmptyAchievementsOverview
{
    public static PersonAchievementsOverviewReader Reader()
    {
        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(default, default).ReturnsForAnyArgs([]);
        var enrollments = Substitute.For<IEnrollmentClient>();
        enrollments.GetEnrollmentsForActorAsync(default, default).ReturnsForAnyArgs([]);
        var visits = Substitute.For<IAttendedVisitRepository>();
        visits.GetLiveBySubjectAsync(default, default).ReturnsForAnyArgs([]);
        var grants = Substitute.For<IRewardGrantRepository>();
        grants.GetRuleBadgesAsync(default, default).ReturnsForAnyArgs([]);
        var rules = Substitute.For<IRewardRuleRepository>();
        rules.GetByOwnerAsync(default, default, default).ReturnsForAnyArgs([]);
        var zone = Substitute.For<IStreakTimeZone>();
        zone.Zone.Returns(TimeZoneInfo.Utc);

        var services = new ServiceCollection();
        services.AddSingleton(clients);
        services.AddSingleton(enrollments);
        services.AddSingleton(visits);
        services.AddSingleton(grants);
        services.AddSingleton(rules);
        services.AddSingleton(zone);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<GetAchievementsOverviewQueryHandler>();
        return new PersonAchievementsOverviewReader(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }
}
