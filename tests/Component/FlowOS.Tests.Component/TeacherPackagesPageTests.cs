// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Pages.Practitioner.ContentHub;
using FlowOS.Web.Components;
using FlowOS.Web.ContentHub;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Media;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Application.Pagination;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Memberships;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #12666 — «Мої абонементи» of a teacher with no space (boards TeacherPackages / DeskTeacherPackages) and its form (PlanNew).
public sealed class TeacherPackagesPageTests : FlowOSTestContext
{
    private readonly FakePlans _plans = new();
    private readonly Guid _teacher = Guid.NewGuid();

    private static TeacherMembershipPlanDto Plan(string name, int visits, bool unlimited, int days, long price, bool active = true) =>
        new(Guid.NewGuid(), name, visits, unlimited, days, price, active, PlanScopes.Default);

    [Fact]
    public void TheListShowsTheTeachersKinds_WithTermsPriceAndState_AndAWithdrawnKindLast()
    {
        _plans.Stored.AddRange([Plan("Trial", 1, false, 7, 15000, active: false), Plan("Basic", 4, false, 30, 80000), Plan("Monthly", 0, true, 30, 220000)]);

        var cut = RenderList();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[data-testid=teacher-plan-row]").Count));
        var rows = cut.FindAll("[data-testid=teacher-plan-row]");
        Assert.Contains("Basic", rows[0].TextContent);
        Assert.Contains("4 classes · 30 days · on sale", rows[0].TextContent);
        Assert.Contains("Unlimited · 30 days · on sale", rows[1].TextContent);
        Assert.Contains("withdrawn", rows[2].TextContent);
        Assert.Contains("tpk-row--off", rows[2].ClassName);
        Assert.Equal($"/practitioner/packages/{_plans.Stored[1].Id}/edit", rows[0].GetAttribute("href"));
        Assert.Equal("3", cut.Find("[data-testid=teacher-plan-count]").TextContent);
        Assert.All(_plans.AskedFor, id => Assert.Equal(_teacher, id.Value));
    }

    [Fact]
    public void WhenTheReadFails_ShowsAnErrorWithARetry_ThenTheList()
    {
        _plans.Stored.Add(Plan("Basic", 4, false, 30, 80000));
        _plans.FailingReads = 1;

        var cut = RenderList();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert] button")));
        cut.Find("[role=alert] button").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=teacher-plan-row]")));
    }

    [Fact]
    public void TheForm_CreatesAPlanInTheTeachersName()
    {
        var cut = RenderForm(planId: null);

        cut.Find("input[name=plan-name]").Change("Basic");
        cut.Find("input[name=plan-visits]").Change("4");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("800");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Single(_plans.Created));
        var (teacher, input) = _plans.Created[0];
        Assert.Equal(_teacher, teacher.Value);
        Assert.Equal(new TeacherPlanInput("Basic", 4, false, 30, 80000, PlanScopes.Default), input);
    }

    [Fact]
    public void WithoutTheGiftFlag_TheFormDrawsNoGiftGroup_AndSaysNothingAboutGifts()
    {
        var cut = RenderForm(planId: null);

        Assert.Empty(cut.FindAll("[data-testid=plan-gift-group]"));
    }

    [Fact]
    public void WithTheGiftFlag_ASwitchedOnPlanIsSavedWithItsMonths()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.MembershipsTeacherGift));
        var cut = RenderForm(planId: null);

        cut.Find("input[name=plan-name]").Change("Basic");
        cut.Find("input[name=plan-visits]").Change("4");
        cut.Find("input[name=plan-validity-days-2]").Change("30");
        cut.Find("input[name=plan-price]").Change("800");
        cut.Find("[name=plan-gift]").Click();
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Single(_plans.Created));
        Assert.Equal(new PlanGiftOfferEdit(MembershipGift.DefaultValidMonths), _plans.Created[0].Item2.GiftOffer);
    }

    [Fact]
    public void TheForm_EditsAPlanAndTakesItOffSale()
    {
        var plan = Plan("Basic", 4, false, 30, 80000);
        _plans.Stored.Add(plan);
        var cut = RenderForm(plan.Id);
        cut.WaitForAssertion(() => Assert.Equal("Basic", cut.Find("input[name=plan-name]").GetAttribute("value")));

        cut.Find("input[name=plan-price]").Change("900");
        cut.FindAll("[role=radio], .flow-segmented button").Last().Click();
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Single(_plans.Updated));
        var (teacher, id, input, active) = _plans.Updated[0];
        Assert.Equal(_teacher, teacher.Value);
        Assert.Equal(plan.Id, id);
        Assert.Equal(90000, input.PriceKopecks);
        Assert.False(active);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderList()
    {
        Register();
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(User())))
            .AddChildContent<TeacherPackagesPage>());
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderForm(Guid? planId)
    {
        Register();
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(User())))
            .AddChildContent<TeacherPlanFormPage>(c => c.Add(p => p.PlanId, planId ?? Guid.Empty)));
    }

    private void Register()
    {
        Services.AddSingleton<ITeacherMembershipPlansClient>(_plans);
        Services.AddSingleton(Substitute.For<IPractitionerClient>());
        _gifts.GetOpenGiftsAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<TeacherOpenGiftRow>>([.. _openGifts]));
        _gifts.GetBuyerReachAsync(Arg.Any<PlatformActorId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(TeacherGiftBuyerReach.None);
        Services.AddSingleton(_gifts);
    }

    private readonly ITeacherGiftSalesClient _gifts = Substitute.For<ITeacherGiftSalesClient>();
    private readonly List<TeacherOpenGiftRow> _openGifts = [];

    private static TeacherOpenGiftRow Gift(string recipient, bool returnDue) => new(
        new TeacherOpenGiftDto(Guid.NewGuid(), Guid.NewGuid(), "Базовий", 4, false, 30, 80000, recipient, new DateTimeOffset(2099, 6, 13, 12, 0, 0, TimeSpan.Zero), returnDue),
        "Анна Шевчук");

    [Fact]
    public void Gifts_AreListedByWhetherTheirMoneyIsToGoBack()
    {
        _openGifts.Add(Gift("Марія", returnDue: false));
        _openGifts.Add(Gift("Андрій", returnDue: true));

        var cut = RenderList();

        cut.WaitForAssertion(() => Assert.Contains("Марія", cut.Find("[data-testid=teacher-gift-waiting-row]").TextContent));
        Assert.Contains("Андрій", cut.Find("[data-testid=teacher-gift-return-row]").TextContent);
        Assert.Contains("800", cut.Find("[data-testid=teacher-gift-return-row]").TextContent);
    }

    [Fact]
    public void WithoutGifts_NoGiftSectionIsDrawn()
    {
        var cut = RenderList();

        Assert.Empty(cut.FindAll("[data-testid=teacher-gifts-waiting], [data-testid=teacher-gifts-return]"));
    }

    [Fact]
    public async Task TheReturnSheet_RecordsHowTheMoneyWentBack()
    {
        var owed = Gift("Андрій", returnDue: true);
        _openGifts.Add(owed);
        var cut = RenderList();
        cut.WaitForAssertion(() => cut.Find("[data-testid=teacher-gift-return-row]"));
        cut.Find("[data-testid=teacher-gift-return-row]").Click();
        var dock = Services.GetRequiredService<ShellDockState>();
        DockKey Done() => dock.Current!.Keys!.Single(k => k.IconName == "check");
        Assert.False(Done().Enabled);

        cut.FindAll("[data-testid=teacher-gift-return-method]")[2].Click();
        Assert.True(Done().Enabled);
        _openGifts.Clear();
        await cut.InvokeAsync(() => Done().OnClick.InvokeAsync());

        await _gifts.Received(1).RefundGiftAsync(
            Arg.Is<PlatformActorId>(t => t.Value == _teacher), owed.Gift.Id, TeacherSalePaymentMethod.Transfer, Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=teacher-gift-return-row]")));
    }

    private ClaimsPrincipal User() =>
        new(new ClaimsIdentity([new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, _teacher.ToString())], "test"));

    private sealed class FakePlans : ITeacherMembershipPlansClient
    {
        public Task<SoldAbonementDetail?> GetSoldDetailAsync(PlatformActorId teacherId, PlatformActorId studentId, Guid membershipId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipDto>> GetSoldToAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipDto>>([]);

        public List<TeacherMembershipPlanDto> Stored { get; } = [];
        public List<PlatformActorId> AskedFor { get; } = [];
        public List<(PlatformActorId, TeacherPlanInput)> Created { get; } = [];
        public List<(PlatformActorId, Guid, TeacherPlanInput, bool)> Updated { get; } = [];
        public int FailingReads { get; set; }

        public Task<IReadOnlyList<TeacherMembershipPlanDto>> GetPlansAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
        {
            AskedFor.Add(teacherId);
            if (FailingReads-- > 0)
                throw new InvalidOperationException("read failed");
            return Task.FromResult<IReadOnlyList<TeacherMembershipPlanDto>>([.. Stored]);
        }

        public Task<TeacherMembershipPlanDto> CreateAsync(PlatformActorId teacherId, TeacherPlanInput input, CancellationToken cancellationToken)
        {
            Created.Add((teacherId, input));
            return Task.FromResult(new TeacherMembershipPlanDto(Guid.NewGuid(), input.Name, input.VisitCount, input.IsUnlimited, input.ValidityDays, input.PriceKopecks, true, input.Scope));
        }

        public Task<TeacherMembershipPlanDto> UpdateAsync(PlatformActorId teacherId, Guid planId, TeacherPlanInput input, bool isActive, CancellationToken cancellationToken)
        {
            Updated.Add((teacherId, planId, input, isActive));
            return Task.FromResult(new TeacherMembershipPlanDto(planId, input.Name, input.VisitCount, input.IsUnlimited, input.ValidityDays, input.PriceKopecks, isActive, input.Scope));
        }

        public Task<FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipSaleDto> SellAsync(PlatformActorId teacherId, Guid planId, PlatformActorId studentId, DateOnly firstDay, CancellationToken cancellationToken) =>
            throw new NotSupportedException("the packages page sells nothing");
    }
}
