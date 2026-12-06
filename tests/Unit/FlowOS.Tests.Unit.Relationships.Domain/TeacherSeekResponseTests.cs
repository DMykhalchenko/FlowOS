// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// What one teacher did with one request (D52-X63c, #12156).
public sealed class TeacherSeekResponseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();

    private static TeacherSeekRequest Open() => TeacherSeekRequest.Publish(
        TenantId.New(), PlatformActorId.New(), "Yin", new SeekWhen(SeekDays.Monday, PartsOfDay.Morning, null),
        SessionFormat.Group, TeacherSeekArrangement.HallRent, null, Now);

    [Fact]
    public void Respond_TakesTheSpacesTenant_AndRaisesTheEvent()
    {
        var request = Open();

        var response = TeacherSeekResponse.Respond(request, _teacher, Now.AddHours(1));

        Assert.Equal(request.TenantId, response.TenantId);
        Assert.Equal(request.Id, response.RequestId);
        Assert.Equal(TeacherSeekResponseKind.Responded, response.Kind);
        var raised = Assert.Single(response.DomainEvents.OfType<TeacherSeekResponded>());
        Assert.Equal(_teacher, raised.TeacherId);
    }

    [Fact]
    public void Dismiss_RaisesNoEvent_TheSpaceNeverLearnsOfIt()
    {
        var response = TeacherSeekResponse.Dismiss(Open(), _teacher, Now);

        Assert.Equal(TeacherSeekResponseKind.Dismissed, response.Kind);
        Assert.Empty(response.DomainEvents);
    }

    [Fact]
    public void Respond_RefusesAClosedRequest()
    {
        var request = Open();
        request.Withdraw(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => TeacherSeekResponse.Respond(request, _teacher, Now));

        Assert.Equal("relationships.teacher_seek_not_open", ex.Message);
    }

    // The sweep may not have run yet: a request at its expiry is no longer answerable.
    [Fact]
    public void Respond_RefusesARequestAtItsExpiry_EvenBeforeTheSweep()
    {
        var request = Open();

        Assert.Throws<InvalidOperationException>(() => TeacherSeekResponse.Respond(request, _teacher, request.ExpiresAtUtc));
        Assert.NotNull(TeacherSeekResponse.Respond(request, _teacher, request.ExpiresAtUtc.AddTicks(-1)));
    }

    [Fact]
    public void ATeacherWhoDismissed_MayStillRespond()
    {
        var request = Open();
        var response = TeacherSeekResponse.Dismiss(request, _teacher, Now);

        response.RespondAfterDismiss(request, Now.AddHours(2));

        Assert.Equal(TeacherSeekResponseKind.Responded, response.Kind);
        Assert.Equal(Now.AddHours(2), response.AtUtc);
        Assert.Single(response.DomainEvents.OfType<TeacherSeekResponded>());
    }

    [Fact]
    public void ATeacherWhoResponded_CannotRespondAgain()
    {
        var request = Open();
        var response = TeacherSeekResponse.Respond(request, _teacher, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => response.RespondAfterDismiss(request, Now));

        Assert.Equal("relationships.teacher_seek_already_answered", ex.Message);
    }
}
