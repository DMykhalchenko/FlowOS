// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// DEC-255 D21-S3/S4/K11 / #7427 — a teacher is asked; the request is Pending until she answers or its deadline passes.
public sealed class SubstitutionRequestTests
{
    private static readonly DateTimeOffset Start = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddDays(-3);
    private static readonly PlatformActorId Host = PlatformActorId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private static SubstitutionRequest Pending(DateTimeOffset? deadline = null, SubstitutionScope scope = SubstitutionScope.ThisClass, Guid? group = null)
        => SubstitutionRequest.Request(TenantId.New(), ScheduleSlotId.New(), scope, group, StudioInstructorId.New(), Teacher, Host, Start, deadline, Now);

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void Request_IsPending_DefaultsTheDeadlineToTheClassStart_AndRaisesTheEvent()
    {
        var request = Pending();

        Assert.Equal(SubstitutionStatus.Pending, request.Status);
        Assert.Equal(Start, request.ResponseDeadlineUtc);
        Assert.Single(request.DomainEvents.OfType<SubstitutionRequested>());
    }

    [Fact]
    public void Accept_ByTheAskedTeacher_IsAcceptedAndRaisesTheEvent()
    {
        var request = Pending();

        request.Accept(Teacher, Now.AddHours(1));

        Assert.Equal(SubstitutionStatus.Accepted, request.Status);
        Assert.Single(request.DomainEvents.OfType<SubstitutionAccepted>());
    }

    [Fact]
    public void Decline_ByTheAskedTeacher_IsDeclined()
    {
        var request = Pending();

        request.Decline(Teacher, Now.AddHours(1));

        Assert.Equal(SubstitutionStatus.Declined, request.Status);
        Assert.Single(request.DomainEvents.OfType<SubstitutionDeclined>());
    }

    [Fact]
    public void SomeoneElse_CannotAnswer()
    {
        var request = Pending();

        Assert.Equal("substitution.not_the_asked_teacher", KeyOf(() => request.Accept(PlatformActorId.New(), Now)));
        Assert.Equal("substitution.not_the_asked_teacher", KeyOf(() => request.Decline(Host, Now)));
    }

    [Fact]
    public void AnAnswerAfterTheDeadline_IsRefused()
    {
        var request = Pending(Now.AddHours(2));

        Assert.Equal("substitution.deadline_passed", KeyOf(() => request.Accept(Teacher, Now.AddHours(3))));
        Assert.Equal(SubstitutionStatus.Pending, request.Status);
    }

    [Fact]
    public void ADecidedRequest_CannotBeDecidedAgain()
    {
        var request = Pending();
        request.Accept(Teacher, Now);

        Assert.Equal("substitution.not_pending", KeyOf(() => request.Decline(Teacher, Now)));
        Assert.Equal("substitution.not_pending", KeyOf(() => request.Accept(Teacher, Now)));
    }

    [Fact]
    public void Expire_MovesAPastDeadlinePendingRequest_AndIsIdempotent()
    {
        var request = Pending(Now.AddHours(2));
        request.ClearDomainEvents();

        Assert.False(request.Expire(Now.AddHours(1)));
        Assert.True(request.Expire(Now.AddHours(3)));
        Assert.False(request.Expire(Now.AddHours(4)));

        Assert.Equal(SubstitutionStatus.Expired, request.Status);
        Assert.Single(request.DomainEvents.OfType<SubstitutionExpired>());
    }

    [Fact]
    public void AnAnsweredRequest_IsNotExpired()
    {
        var request = Pending(Now.AddHours(2));
        request.Accept(Teacher, Now.AddHours(1));

        Assert.False(request.Expire(Now.AddHours(5)));
        Assert.Equal(SubstitutionStatus.Accepted, request.Status);
    }

    [Fact]
    public void Cancel_ByTheHost_WithdrawsAPendingRequest()
    {
        var request = Pending();

        request.Cancel(Host, Now);

        Assert.Equal(SubstitutionStatus.Cancelled, request.Status);
        Assert.Single(request.DomainEvents.OfType<SubstitutionCancelled>());
    }

    [Fact]
    public void Cancel_ByTheAskedTeacher_IsRefused()
        => Assert.Equal("substitution.not_the_requester", KeyOf(() => Pending().Cancel(Teacher, Now)));

    [Fact]
    public void ADeadlineAfterTheClassStart_IsRefused()
        => Assert.Equal("substitution.deadline_after_class_start", KeyOf(() => Pending(Start.AddMinutes(1))));

    [Fact]
    public void ADeadlineInThePast_IsRefused()
        => Assert.Equal("substitution.deadline_in_past", KeyOf(() => Pending(Now.AddMinutes(-1))));

    [Fact]
    public void AClassThatHasBegun_CannotBeAskedAbout()
        => Assert.Equal("substitution.class_already_started", KeyOf(() =>
            SubstitutionRequest.Request(TenantId.New(), ScheduleSlotId.New(), SubstitutionScope.ThisClass, null, StudioInstructorId.New(), Teacher, Host, Start, null, Start)));

    [Fact]
    public void AskingYourself_IsRefused()
        => Assert.Equal("substitution.cannot_ask_yourself", KeyOf(() =>
            SubstitutionRequest.Request(TenantId.New(), ScheduleSlotId.New(), SubstitutionScope.ThisClass, null, StudioInstructorId.New(), Host, Host, Start, null, Now)));

    [Fact]
    public void TheSeriesScope_NeedsAGroup_AndTheSingleScopeMustNotHaveOne()
    {
        Assert.Equal("substitution.series_requires_group", KeyOf(() => Pending(scope: SubstitutionScope.WholeSeries)));
        Assert.Equal("substitution.group_requires_series_scope", KeyOf(() => Pending(group: Guid.NewGuid())));
        Assert.Equal(SubstitutionScope.WholeSeries, Pending(scope: SubstitutionScope.WholeSeries, group: Guid.NewGuid()).Scope);
    }

    [Fact]
    public void TheRequest_BelongsToTheStudio_NotToAnotherTenant()
    {
        var studio = TenantId.New();
        var request = SubstitutionRequest.Request(studio, ScheduleSlotId.New(), SubstitutionScope.ThisClass, null, StudioInstructorId.New(), Teacher, Host, Start, null, Now);

        Assert.Equal(studio, request.TenantId);
        Assert.Equal(studio, request.DomainEvents.OfType<SubstitutionRequested>().Single().TenantId);
    }
}
