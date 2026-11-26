// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.People;
using FlowOS.Web.Security;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #11449 — the spaces of a studio and the plans of the enrol picker read in one order wherever a screen lists them. The repositories return the halls by name (SQL collation) and the plans newest first;
// the clients are where the order a reader sees is set: halls by the name on the row (the first one is the wizards' default space), the picker's plans by title, the id last.
public sealed class ListOrderClientsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    private static IReadOnlyList<Hall> HallsInTheRepositoriesOrder(TenantId tenant) =>
        [.. new[] { "Яхонт", "Бета", "Бета", "Альфа" }.Select(n => Hall.Create(tenant, n, 10))];

    private static void AssertByNameThenId(IReadOnlyList<(Guid Id, string Name)> rows)
    {
        Assert.Equal(["Альфа", "Бета", "Бета", "Яхонт"], rows.Select(r => r.Name));
        var twins = rows.Where(r => r.Name == "Бета").Select(r => r.Id).ToList();
        Assert.Equal(twins.Order(), twins);
    }

    [Fact]
    public async Task TheSchedulingWizardsHalls_ReadByName_TheIdBreaksATie()
    {
        var tenant = TenantId.New();
        var repository = Substitute.For<IHallRepository>();
        repository.GetByTenantAsync(tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult(HallsInTheRepositoriesOrder(tenant)));
        var services = new ServiceCollection().AddSingleton(repository).AddScoped<GetHallsHandler>();

        var halls = await new ScheduleAdminClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>()).GetHallsAsync(tenant, CancellationToken.None);

        AssertByNameThenId([.. halls.Select(h => (h.Id, h.Name))]);
    }

    [Fact]
    public async Task TheVenuesPagesHalls_ReadByName_TheIdBreaksATie()
    {
        var tenant = TenantId.New();
        var repository = Substitute.For<IHallRepository>();
        repository.GetByTenantAsync(tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult(HallsInTheRepositoriesOrder(tenant)));
        var services = new ServiceCollection().AddSingleton(repository).AddScoped<GetHallsHandler>();

        var halls = await new HostCalendarClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>()).GetHallsAsync(tenant.Value, CancellationToken.None);

        AssertByNameThenId([.. halls.Select(h => (h.Id, h.Name))]);
    }

    [Fact]
    public async Task TheEnrolPickersPlans_ReadByTitle_TheIdBreaksATie_WhateverOrderTheRepositoryReturnsThem()
    {
        var tenant = TenantId.New();
        var owner = PlanOwner.Studio(tenant);
        var plans = new[] { "Яхонт", "Бета", "Бета", "Альфа" }.Select((title, i) =>
        {
            var plan = LearningPath.Create(owner, $"plan-{i}", title, Now.AddMinutes(-i));
            plan.AddStep("Урок", null, null, isRequired: true, Now);
            plan.Publish(Now.AddMinutes(-i));
            return plan;
        }).ToList();
        var repository = Substitute.For<ILearningPathRepository>();
        repository.GetPagedAsync(owner, LearningPathStatus.Published, Arg.Any<PageRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(IReadOnlyList<LearningPath> Items, int Total)>((plans, plans.Count)));
        var services = new ServiceCollection().AddSingleton(repository).AddScoped<GetOwnedLearningPathsQueryHandler>();

        var page = await new LearningPathClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>())
            .GetTenantPathsAsync(tenant, LearningPathStatus.Published, PageRequest.Of(1, 500), CancellationToken.None);

        AssertByNameThenId([.. page.Items.Select(p => (p.Id, p.Title))]);
    }

    [Fact]
    public async Task TheTeachersPlanChoices_ReadByTitle_TheIdBreaksATie_WhateverOrderTheRepositoryReturnsThem()
    {
        var teacher = PlatformActorId.New();
        var owner = PlanOwner.Practitioner(teacher);
        var plans = new[] { "Яхонт", "Бета", "Бета", "Альфа" }.Select((title, i) =>
        {
            var plan = LearningPath.Create(owner, $"plan-{i}", title, Now.AddMinutes(-i));
            plan.AddStep("Урок", null, null, isRequired: true, Now);
            plan.Publish(Now.AddMinutes(-i));
            return plan;
        }).ToList();
        var paths = Substitute.For<ILearningPathRepository>();
        paths.GetPagedAsync(owner, LearningPathStatus.Published, Arg.Any<PageRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(IReadOnlyList<LearningPath> Items, int Total)>((plans, plans.Count)));
        var enrollments = Substitute.For<IEnrollmentRepository>();
        enrollments.GetForSubjectsAsync(Arg.Any<IReadOnlyCollection<EnrollmentSubject>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Enrollment>>([]));
        var services = new ServiceCollection().AddSingleton(paths).AddSingleton(enrollments)
            .AddScoped<GetOwnedLearningPathsQueryHandler>().AddScoped<GetEnrollmentsForSubjectsQueryHandler>();

        var choices = await new PeopleClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), Substitute.For<ISpaceStaffGuard>())
            .GetTeacherPlanChoicesAsync(teacher, PlatformActorId.New(), CancellationToken.None);

        AssertByNameThenId([.. choices.Select(c => (c.PathId, c.Title))]);
    }
}
