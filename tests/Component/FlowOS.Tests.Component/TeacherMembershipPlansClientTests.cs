// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #12666 — the real client over the real handlers: every read and write is keyed by the teacher, so another teacher's plan is neither listed nor changed.
public sealed class TeacherMembershipPlansClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    private readonly ITeacherMembershipRepository _repository = Substitute.For<ITeacherMembershipRepository>();
    private readonly TeacherMembershipPlansClient _client;

    public TeacherMembershipPlansClientTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_repository);
        services.AddSingleton<TimeProvider>(new Clock(Now));
        services.AddScoped<GetTeacherMembershipPlansHandler>();
        services.AddScoped<CreateTeacherMembershipPlanHandler>();
        services.AddScoped<UpdateTeacherMembershipPlanHandler>();
        _client = new TeacherMembershipPlansClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    [Fact]
    public async Task Create_SavesAPlanOwnedByTheTeacher()
    {
        var teacher = PlatformActorId.New();

        var created = await _client.CreateAsync(teacher, new TeacherPlanInput("Basic", 4, false, 30, 80000, PlanScopes.Default), CancellationToken.None);

        await _repository.Received(1).AddPlanAsync(Arg.Is<TeacherMembershipPlan>(p => p.ActorId == teacher && p.Name == "Basic"), Arg.Any<CancellationToken>());
        Assert.True(created.IsActive);
    }

    [Fact]
    public async Task Update_OfAnotherTeachersPlan_IsNotFound_AndNothingIsSaved()
    {
        var owner = PlatformActorId.New();
        var plan = TeacherMembershipPlan.Create(owner, "Basic", 4, false, 30, 80000, Now);
        _repository.FindPlanAsync(plan.Id, owner, Arg.Any<CancellationToken>()).Returns(plan);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _client.UpdateAsync(PlatformActorId.New(), plan.Id.Value, new TeacherPlanInput("Mine now", 4, false, 30, 1, PlanScopes.Default), false, CancellationToken.None));

        Assert.Equal("membership.plan_not_found", ex.Message);
        Assert.Equal("Basic", plan.Name);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_ByTheOwner_ChangesTheOfferAndItsSaleState()
    {
        var owner = PlatformActorId.New();
        var plan = TeacherMembershipPlan.Create(owner, "Basic", 4, false, 30, 80000, Now);
        _repository.FindPlanAsync(plan.Id, owner, Arg.Any<CancellationToken>()).Returns(plan);

        var dto = await _client.UpdateAsync(owner, plan.Id.Value, new TeacherPlanInput("Standard", 8, false, 60, 140000, PlanScopes.Default), false, CancellationToken.None);

        Assert.Equal("Standard", dto.Name);
        Assert.False(dto.IsActive);
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
