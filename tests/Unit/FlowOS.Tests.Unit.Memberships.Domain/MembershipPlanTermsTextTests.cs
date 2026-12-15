// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// #10850 (owner 2026-11-18) — «Умови користування» is plain text PER PLAN, copied onto the purchase at request time.
public sealed class MembershipPlanTermsTextTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private static MembershipPlan NewPlan(string? termsText = null) =>
        MembershipPlan.Create(TenantId.New(), "Базовий", 4, false, 30, 190000, termsText: termsText);

    [Fact]
    public void Plan_HasNoTermsUnlessAsked() => Assert.Null(NewPlan().TermsText);

    [Fact]
    public void Plan_KeepsTheTrimmedText_AndAnEmptyOneIsNoText()
    {
        Assert.Equal("Пауза — до 14 днів.\nОсобистий.", NewPlan("  Пауза — до 14 днів.\nОсобистий.  ").TermsText);
        Assert.Null(NewPlan("   ").TermsText);
        Assert.Null(NewPlan("").TermsText);
    }

    [Fact]
    public void Text_OfExactlyTheLimit_IsAccepted_OneOverIsNot()
    {
        Assert.Equal(MembershipPlan.TermsTextMaxLength, NewPlan(new string('а', MembershipPlan.TermsTextMaxLength)).TermsText!.Length);

        var ex = Assert.Throws<InvalidOperationException>(() => NewPlan(new string('а', MembershipPlan.TermsTextMaxLength + 1)));
        Assert.Equal("membership.plan_terms_invalid", ex.Message);
    }

    [Theory]
    [InlineData("a\0b")]
    [InlineData("a\u0007b")]
    [InlineData("a\u001bb")]
    public void Text_WithAControlCharacter_IsRefused(string text) =>
        Assert.Equal("membership.plan_terms_invalid", Assert.Throws<InvalidOperationException>(() => NewPlan(text)).Message);

    [Fact]
    public void Text_MayCarryALineBreakAndATab() => Assert.Equal("a\r\n\tb", NewPlan("a\r\n\tb").TermsText);

    [Fact]
    public void SetTermsText_ChangesItAndRaisesTheUpdate_AndTheSameTextRaisesNothing()
    {
        var plan = NewPlan();

        plan.SetTermsText("Нові умови", Now);
        Assert.Equal("Нові умови", plan.TermsText);
        Assert.Single(plan.DomainEvents.OfType<MembershipPlanUpdated>());

        plan.SetTermsText("  Нові умови ", Now);
        Assert.Single(plan.DomainEvents.OfType<MembershipPlanUpdated>());

        plan.SetTermsText(null, Now);
        Assert.Null(plan.TermsText);
        Assert.Equal(2, plan.DomainEvents.OfType<MembershipPlanUpdated>().Count());
    }

    [Fact]
    public void SetTermsText_RefusesAnOverLongText_AndKeepsTheOldOne()
    {
        var plan = NewPlan("Було");

        Assert.Equal(
            "membership.plan_terms_invalid",
            Assert.Throws<InvalidOperationException>(() => plan.SetTermsText(new string('x', MembershipPlan.TermsTextMaxLength + 1), Now)).Message);
        Assert.Equal("Було", plan.TermsText);
    }

    [Fact]
    public void UpdateDetails_DoesNotTouchTheText()
    {
        var plan = NewPlan("Умови");

        plan.UpdateDetails("Інша назва", 4, false, 30, 190000, PlanScopes.Default);

        Assert.Equal("Умови", plan.TermsText);
    }

    [Fact]
    public void Purchase_KeepsTheTextTheBuyerSaw_WhateverThePlanSaysLater()
    {
        var plan = NewPlan("Умови до зміни");
        var purchase = MembershipPurchase.Request(plan, MembershipClientId.New(), Now);

        plan.SetTermsText("Умови після зміни", Now);

        Assert.Equal("Умови до зміни", purchase.TermsText);
        Assert.Equal("Умови після зміни", plan.TermsText);
    }

    [Fact]
    public void Purchase_OfAPlanWithoutTerms_HasNone() =>
        Assert.Null(MembershipPurchase.Request(NewPlan(), MembershipClientId.New(), Now).TermsText);
}
