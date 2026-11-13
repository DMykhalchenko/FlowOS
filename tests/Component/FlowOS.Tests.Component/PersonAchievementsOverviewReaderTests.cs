// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Gamification;
using FlowOS.Web.LearningPaths;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7335 (DEC-403) — the person behind «Навчання» is their actor and their client in every studio; their places are those studios and the
// teachers of their plans. The read is asked for exactly those subjects, so another person's rows are never in it.
public sealed class PersonAchievementsOverviewReaderTests
{
    private static readonly PlatformActorId Me = PlatformActorId.New();
    private static readonly TenantId StudioA = TenantId.New();
    private static readonly PlatformActorId PlanTeacher = PlatformActorId.New();

    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly IEnrollmentClient _enrollments = Substitute.For<IEnrollmentClient>();
    private readonly IAttendedVisitRepository _visits = Substitute.For<IAttendedVisitRepository>();
    private readonly IRewardGrantRepository _grants = Substitute.For<IRewardGrantRepository>();
    private readonly IRewardRuleRepository _rules = Substitute.For<IRewardRuleRepository>();

    private PersonAchievementsOverviewReader Reader()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_clients);
        services.AddSingleton(_enrollments);
        services.AddSingleton(_visits);
        services.AddSingleton(_grants);
        services.AddSingleton(_rules);
        var zone = Substitute.For<IStreakTimeZone>();
        zone.Zone.Returns(TimeZoneInfo.Utc);
        services.AddSingleton(zone);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<GetAchievementsOverviewQueryHandler>();
        return new PersonAchievementsOverviewReader(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    [Fact]
    public async Task ThePersonIsTheirActorAndEveryStudiosClient_AndTheirPlacesAreThoseStudiosAndTheirPlansTeachers()
    {
        var client = Client.Create(StudioA, "Анна", "Коваль", gdprConsentGiven: true);
        _clients.GetByLinkedActorAcrossTenantsAsync(Me, Arg.Any<CancellationToken>()).Returns([client]);
        _enrollments.GetEnrollmentsForActorAsync(Me, Arg.Any<CancellationToken>()).Returns([
            new StudentEnrollmentSummary(null, null, PlanOwner.Practitioner(PlanTeacher), Guid.NewGuid(), Guid.NewGuid(), "Основи", "Active",
                new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero), null, 8, 4),
        ]);
        _visits.GetLiveBySubjectAsync(default, default).ReturnsForAnyArgs([]);
        _grants.GetRuleBadgesAsync(default, default).ReturnsForAnyArgs([]);
        _rules.GetByOwnerAsync(default, default, default).ReturnsForAnyArgs([]);

        await Reader().ReadAsync(Me, CancellationToken.None);

        await _visits.Received(1).GetLiveBySubjectAsync(GamificationSubject.OfActor(Me), Arg.Any<CancellationToken>());
        await _visits.Received(1).GetLiveBySubjectAsync(GamificationSubject.OfClient(client.Id.Value), Arg.Any<CancellationToken>());
        await _visits.ReceivedWithAnyArgs(2).GetLiveBySubjectAsync(default, default);
        await _rules.Received(1).GetByOwnerAsync(RewardOwner.Studio(StudioA), false, Arg.Any<CancellationToken>());
        await _rules.Received(1).GetByOwnerAsync(RewardOwner.Practitioner(PlanTeacher), false, Arg.Any<CancellationToken>());
    }
}
