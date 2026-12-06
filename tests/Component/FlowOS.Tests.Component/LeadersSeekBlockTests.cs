using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X63c (#12156, board LeadersSeek): the open request and the teachers who answered it, on top of «Ведучі». Each assertion of presence has its control: the flag off, no request, a row that is not invitable.
public sealed class LeadersSeekBlockTests : FlowOSTestContext
{
    private static readonly TenantId Space = TenantId.New();

    private readonly ISpaceTeacherSeekClient _seek = Substitute.For<ISpaceTeacherSeekClient>();
    private readonly ILeaderInviteClient _invites = Substitute.For<ILeaderInviteClient>();

    private static TeacherSeekRequestDto Request() => new(
        TeacherSeekRequestId.New(), "Vinyasa", new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null), SessionFormat.Group, TeacherSeekArrangement.InSchedule, 7,
        new DateTimeOffset(2027, 1, 3, 9, 0, 0, TimeSpan.Zero));

    private static TeacherInviteRow Teacher(string name, TeacherInviteState state) =>
        new(Guid.NewGuid(), Guid.NewGuid(), name, null, ["Vinyasa"], "Київ", state, null, null, name.ToLowerInvariant());

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Render(
        bool flagOn, IReadOnlyList<TeacherSeekRequestDto> open, params TeacherInviteRow[] responders)
    {
        Services.AddSingleton<IReleaseFlagGate>(flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeekTeacher) : new OffReleaseFlagGate());
        _seek.GetOpenAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(open);
        _invites.GetSeekRespondersAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<TeacherSeekRequestId>(), Arg.Any<CancellationToken>())
            .Returns(responders);
        Services.AddScoped(_ => _seek);
        Services.AddScoped(_ => _invites);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<LeadersSeekBlock>(child => child.Add(c => c.Tenant, Space)));
    }

    [Fact]
    public void TheOpenRequest_ListsWhoAnswered_AndOnlyAnInvitableRowOffersTheInvitation()
    {
        var cut = Render(true, [Request()], Teacher("Olena", TeacherInviteState.Invitable), Teacher("Ira", TeacherInviteState.Pending));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=leaders-seek-responder]").Count));
        Assert.Contains("2", cut.Find("[data-testid=leaders-seek-responded]").TextContent);
        Assert.Equal("/p/olena", cut.FindAll("a[data-testid=leaders-seek-profile]")[0].GetAttribute("href"));
        Assert.Single(cut.FindAll("button[name=leaders-seek-invite]"));
    }

    [Fact]
    public void EveryResponder_HasAnEnvelope_ToWriteToThemAsTheSpace_WhateverTheirInvitationState()
    {
        var invitable = Teacher("Olena", TeacherInviteState.Invitable);
        var pending = Teacher("Ira", TeacherInviteState.Pending);
        var cut = Render(true, [Request()], invitable, pending);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("a[data-testid=leaders-seek-write]").Count));
        Assert.Equal($"/me/messages/c/new?with={invitable.ActorId}&as={Space.Value}", cut.FindAll("a[data-testid=leaders-seek-write]")[0].GetAttribute("href"));
        Assert.Equal($"/me/messages/c/new?with={pending.ActorId}&as={Space.Value}", cut.FindAll("a[data-testid=leaders-seek-write]")[1].GetAttribute("href"));
    }

    [Fact]
    public void WithTheFlagOff_NothingIsDrawn_AndNothingIsRead()
    {
        var cut = Render(false, [Request()], Teacher("Olena", TeacherInviteState.Invitable));

        Assert.Empty(cut.FindAll("[data-testid=leaders-seek]"));
        _seek.DidNotReceiveWithAnyArgs().GetOpenAsync(default, default, default);
    }

    [Fact]
    public void WithNoOpenRequest_NothingIsDrawn() =>
        Assert.Empty(Render(true, []).FindAll("[data-testid=leaders-seek]"));

    [Fact]
    public void TheInvitationButton_InvitesThatTeacher()
    {
        var row = Teacher("Olena", TeacherInviteState.Invitable);
        var cut = Render(true, [Request()], row);

        cut.WaitForElement("button[name=leaders-seek-invite]").Click();

        cut.WaitForAssertion(() => _invites.Received(1).InviteAsync(
            Space, Arg.Any<FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty>(), row.ProfileId, row.ActorId, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void RenewAndClose_CallTheirOwnHandlers_AndChangeOpensThePrefilledSheet()
    {
        var request = Request();
        var cut = Render(true, [request]);

        cut.WaitForElement("button[name=leaders-seek-renew]").Click();
        cut.WaitForAssertion(() => _seek.Received(1).RenewAsync(Arg.Any<PlatformActorId>(), Space, request.Id, Arg.Any<CancellationToken>()));
        _seek.DidNotReceiveWithAnyArgs().WithdrawAsync(default, default, default, default);

        cut.Find("button[name=leaders-seek-close]").Click();
        cut.WaitForAssertion(() => _seek.Received(1).WithdrawAsync(Arg.Any<PlatformActorId>(), Space, request.Id, Arg.Any<CancellationToken>()));

        cut.Find("button[name=leaders-seek-change]").Click();
        cut.WaitForAssertion(() => Assert.Equal("Vinyasa", cut.Find("[data-testid=seek-teacher-discipline]").TextContent.Trim()));
    }
}
