using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using NSubstitute;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

// A family membership with a child on it, served the way the repository serves it.
internal static class FamilyMemberships
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    public static Membership Family(TenantId tenant, Client owner, Client member, bool isChild = true)
    {
        var membership = Membership.Create(tenant, new MembershipClientId(owner.Id.Value), "Family", 8, Start, Start.AddDays(3650), seats: 3, allowsChildren: true);
        membership.AddMember(new MembershipClientId(member.Id.Value), isChild, Start);
        return membership;
    }

    public static IMembershipRepository Of(TenantId tenant, Client owner, Client member, bool isChild = true)
    {
        var membership = Family(tenant, owner, member, isChild);
        var repository = Substitute.For<IMembershipRepository>();
        repository.GetSharedWithClientAsync(tenant, new MembershipClientId(member.Id.Value), Arg.Any<CancellationToken>()).Returns([membership]);
        return repository;
    }
}

// #13694 — who is told about the booking of a member of a family membership.
public sealed class FamilyAddresseeTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Client _owner;
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();

    public FamilyAddresseeTests()
    {
        _owner = Client.Create(_tenant, "Olena", "Koval", "owner@example.test", gdprConsentGiven: true);
        _clients.FindAsync(_owner.Id, _tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Client?>(_owner));
    }

    private Task<(Client? Client, string? ChildName)> Resolve(IMembershipRepository memberships, Client booked, Guid? membershipId = null) =>
        new FamilyAddressee(memberships, _clients, Substitute.For<IBookingRepository>()).ForAsync(_tenant, booked, membershipId, CancellationToken.None);

    [Fact]
    public async Task AnAdultMember_IsToldThemselves()
    {
        var adult = Client.Create(_tenant, "Ira", "Koval", "ira@example.test", gdprConsentGiven: true);

        var told = await Resolve(FamilyMemberships.Of(_tenant, _owner, adult, isChild: false), adult);

        Assert.Same(adult, told.Client);
        Assert.Null(told.ChildName);
    }

    [Fact]
    public async Task AChildWithAnAccount_IsToldThemselves()
    {
        var child = Client.CreateLinked(_tenant, PlatformActorId.New(), "child@example.test", "Marko");

        var told = await Resolve(FamilyMemberships.Of(_tenant, _owner, child), child);

        Assert.Same(child, told.Client);
    }

    // The booking of a removed member stays (owner 28.12): it still says which membership it was taken from.
    [Fact]
    public async Task AChildRemovedFromTheMembership_IsStillToldThroughTheOwner()
    {
        var child = Client.Create(_tenant, "Marko", "Koval", gdprConsentGiven: true);
        var membership = FamilyMemberships.Family(_tenant, _owner, child);
        membership.RemoveMember(new MembershipClientId(child.Id.Value), new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero));
        var memberships = Substitute.For<IMembershipRepository>();
        memberships.FindAsync(membership.Id, _tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Membership?>(membership));
        memberships.GetSharedWithClientAsync(_tenant, Arg.Any<MembershipClientId>(), Arg.Any<CancellationToken>()).Returns([]);

        var told = await Resolve(memberships, child, membership.Id.Value);

        Assert.Same(_owner, told.Client);
        Assert.Equal("Marko", told.ChildName);
    }

    // D22-P4 — the in-app line and the letter name the child, the lock screen does not.
    [Fact]
    public void ThePush_CarriesTheClassWithoutTheChild()
    {
        var named = ChildClassName.Add(new Dictionary<string, string> { ["ClassName"] = "Yoga", ["When"] = "5 January, 18:00" }, "Marko");
        var templates = Substitute.For<IEmailTemplateResolver>();
        IReadOnlyDictionary<string, string>? rendered = null;
        templates.Resolve(Arg.Any<string>(), Arg.Do<IReadOnlyDictionary<string, string>?>(p => rendered = p)).Returns(("s", "b"));
        var request = NotificationRequest.Create(_tenant, NotificationChannel.WebPush, ParticipantReminderSweeper.TemplateKey, "actor:" + Guid.NewGuid(), "c", channelConfigured: true, duplicateRequest: false, parameters: named);

        new WebPushPayloadResolver(templates).Resolve(request);

        Assert.Equal("Yoga · Marko", named["ClassName"]);
        Assert.Equal("Yoga", rendered!["ClassName"]);
    }
}
