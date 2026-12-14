// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.Memberships;
using FlowOS.Web.Platform;
using FlowOS.Web.Practitioner;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X39c (#11551) — what /gift/{Code} may do: the real client over the real handlers, the stores as doubles. A client record is made only for a gift that can be activated by this person.
public sealed class GiftRedemptionClientTests
{
    private static readonly DateTimeOffset Paid = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    // 00:30 of 7 January in Kyiv while UTC is still on the 6th.
    private static readonly DateTimeOffset Pressed = new(2027, 1, 6, 22, 30, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _buyer = PlatformActorId.New();
    private readonly PlatformActorId _recipient = PlatformActorId.New();
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly IStudentClient _students = Substitute.For<IStudentClient>();
    private readonly IPractitionerClient _practitioners = Substitute.For<IPractitionerClient>();
    private readonly IActorAddressResolver _accounts = Substitute.For<IActorAddressResolver>();
    private readonly UserManager<FlowOSUser> _users = Substitute.For<UserManager<FlowOSUser>>(
        Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
    private readonly Tenant _tenant;
    private readonly ITeacherMembershipRepository _teacherGifts = Substitute.For<ITeacherMembershipRepository>();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly List<TeacherMembership> _teacherMemberships = [];
    private readonly List<Client> _added = [];

    public GiftRedemptionClientTests()
    {
        _tenant = Tenant.Create(_space, "Простір Дихання", "dyhannia");
        _tenants.FindAsync(_space, Arg.Any<CancellationToken>()).Returns(_tenant);
        _clients.AddAsync(Arg.Do<Client>(_added.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _clients.FindAsync(Arg.Any<ClientId>(), _space, Arg.Any<CancellationToken>()).Returns(c => _added.SingleOrDefault(x => x.Id == c.Arg<ClientId>()));
        NameTheBuyer("Олена");
        _accounts.FindLiveAccountAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(new ActorAccount("buyer@example.com"));
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Pressed;
    }

    private void NameTheBuyer(string name) => _students.GetOwnProfileAsync(_buyer, Arg.Any<CancellationToken>())
        .Returns(new StudentProfileDto(Guid.NewGuid(), _buyer.Value, name, "Active", [], false, null, Paid));

    private MembershipGift Sold()
    {
        var plan = MembershipPlan.Create(_space, "8 занять", 8, false, 30, 160_000, firstVisitStartWithinDays: 14, giftValidMonths: 6);
        var purchase = MembershipPurchase.RequestGift(plan, MembershipClientId.New(), _buyer, "Марія", "Більше руху", Paid);
        var gift = purchase.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid);
        _gifts.FindByCodeAsync(gift.Code, Arg.Any<CancellationToken>()).Returns(gift);
        _purchases.FindAsync(purchase.Id, _space, Arg.Any<CancellationToken>()).Returns(purchase);
        return gift;
    }

    private GiftRedemptionClient Client() => new(new ServiceCollection()
        .AddSingleton(_gifts)
        .AddSingleton(_teacherGifts)
        .AddSingleton(_profiles)
        .AddScoped<GetTeacherGiftByCodeQueryHandler>()
        .AddScoped<ActivateTeacherMembershipGiftHandler>()
        .AddSingleton(_purchases)
        .AddSingleton(_memberships)
        .AddSingleton(_tenants)
        .AddSingleton(_clients)
        .AddSingleton(_students)
        .AddSingleton(_practitioners)
        .AddSingleton(_accounts)
        .AddSingleton(_users)
        .AddSingleton<TimeProvider>(new Clock())
        .AddSingleton(new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new Clock()))
        .AddSingleton<ILinkedClientCommandLookup>(new FixedLinkedClientCommandLookup())
        .AddScoped<GetGiftByCodeQueryHandler>()
        .AddScoped<ActivateMembershipGiftHandler>()
        .AddScoped<ResolveOrCreateLinkedClientHandler>()
        .BuildServiceProvider()
        .GetRequiredService<IServiceScopeFactory>());

    private TeacherMembershipGift SoldByTeacher()
    {
        var plan = TeacherMembershipPlan.Create(_teacher, "8 занять", 8, false, 60, 140_000, Paid, PlanScope.Group, giftValidMonths: 6);
        var order = plan.OrderGift(_buyer, "Марія", "Більше руху", Paid);
        var gift = order.ConfirmPayment(TeacherSalePaymentMethod.Cash, GiftCode.New(), Paid, TimeZoneInfo.Utc);
        _teacherGifts.FindGiftByCodeAsync(gift.Code, Arg.Any<CancellationToken>()).Returns(gift);
        _teacherGifts.FindGiftOrderAsync(order.Id, _buyer, Arg.Any<CancellationToken>()).Returns(order);
        _teacherGifts.AddAsync(Arg.Do<TeacherMembership>(_teacherMemberships.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _teacherGifts.TrySaveConcurrentlyAsync(gift, Arg.Any<CancellationToken>()).Returns(true);
        _profiles.FindByActorAsync(_teacher, Arg.Any<CancellationToken>()).Returns(PractitionerProfile.Create(_teacher, "Olena Koval"));
        return gift;
    }

    // #12603 (D52-X88) — a teacher with no space: no client record and no tenant, the membership is the teacher's own.
    [Fact]
    public async Task ATeachersGift_ReadsWithTheTeacher_AndActivatesIntoTheirMembership()
    {
        var gift = SoldByTeacher();
        var client = Client();

        var offer = await client.ReadAsync(gift.Code.Value, viewer: null, CancellationToken.None);
        Assert.Equal(GiftView.Offer, offer.View);
        Assert.Equal((true, "Olena Koval", "olena-koval", "Олена"), (offer.Gift!.FromTeacher, offer.Gift.StudioName, offer.Gift.StudioSlug, offer.Gift.GiverName));
        // The term is counted from the space-less teacher's calendar day: 7 January in Kyiv, sixty days.
        Assert.Equal(new DateOnly(2027, 3, 7), offer.Gift.EndsIfActivatedToday);

        var sheet = await client.ActivateAsync(gift.Code.Value, _recipient, CancellationToken.None);

        Assert.Equal(GiftView.Activated, sheet.View);
        var made = Assert.Single(_teacherMemberships);
        Assert.Equal((_teacher, _recipient, 8), (made.ActorId, made.StudentId, made.RemainingVisits));
        Assert.Equal((GiftState.Activated, _recipient), (gift.State, gift.ActivatedBy!.Value));
        await AssertNothingWasMade();
    }

    [Fact]
    public async Task TheTeacherWhoSellsIt_HasNothingToActivate()
    {
        var gift = SoldByTeacher();

        var sheet = await Client().ActivateAsync(gift.Code.Value, _teacher, CancellationToken.None);

        Assert.Equal(GiftView.Own, sheet.View);
        Assert.Empty(_teacherMemberships);
        Assert.Equal(GiftState.Issued, gift.State);
    }

    [Fact]
    public async Task ALostRace_ReadsWhatTheGiftIsNow()
    {
        var gift = SoldByTeacher();
        var other = PlatformActorId.New();
        _teacherGifts.TrySaveConcurrentlyAsync(gift, Arg.Any<CancellationToken>()).Returns(_ => false);
        var order = 0;
        _teacherGifts.FindGiftByCodeAsync(gift.Code, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            // The first two reads (the page's and the handler's) see it open; after the refused save it is somebody else's.
            if (++order <= 2)
                return gift;
            var theirs = SoldByTeacher();
            theirs.Activate(other, MembershipId.New(), Pressed);
            return theirs;
        });

        var sheet = await Client().ActivateAsync(gift.Code.Value, _recipient, CancellationToken.None);

        Assert.Equal(GiftView.Taken, sheet.View);
    }

    private Client BlockedRecord(PlatformActorId? linked)
    {
        var client = linked is { } actor
            ? FlowOS.Modules.CRM.Domain.Aggregates.Client.CreateLinked(_space, actor, "actor@example.com", "Марія", null, null)
            : FlowOS.Modules.CRM.Domain.Aggregates.Client.Create(_space, "Марія", "К", "actor@example.com", gdprConsentGiven: true);
        client.Block();
        return client;
    }

    private async Task AssertNothingWasMade()
    {
        Assert.Empty(_added);
        await _memberships.DidNotReceive().AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnOpenGift_ReadsAsAnOffer_WithTheGiversName_AndMakesNoClient()
    {
        var gift = Sold();

        var sheet = await Client().ReadAsync(gift.Code.Value, viewer: null, CancellationToken.None);

        Assert.Equal(GiftView.Offer, sheet.View);
        Assert.Equal(("Простір Дихання", "dyhannia", "Олена", "Марія", "Більше руху"),
            (sheet.Gift!.StudioName, sheet.Gift.StudioSlug, sheet.Gift.GiverName, sheet.Gift.RecipientName, sheet.Gift.Wish));
        Assert.Equal((8, 30, 14), (sheet.Gift.VisitCount, sheet.Gift.ValidityDays, sheet.Gift.FirstVisitStartWithinDays!.Value));
        await AssertNothingWasMade();
    }

    [Fact]
    public async Task AGiverNamedByTheirNumber_HasNoName()
    {
        var gift = Sold();
        NameTheBuyer("+380501234567");

        var sheet = await Client().ReadAsync(gift.Code.Value, viewer: null, CancellationToken.None);

        Assert.Null(sheet.Gift!.GiverName);
    }

    // #12080 (owner, 04.12) — a buyer who deleted their account is no one's name on the gift, while the recipient's name and the wish still reach the recipient.
    [Fact]
    public async Task AGiverWhoDeletedTheirAccount_HasNoName_AndTheGiftKeepsItsWords()
    {
        var gift = Sold();
        _accounts.FindLiveAccountAsync(_buyer, Arg.Any<CancellationToken>()).Returns((ActorAccount?)null);

        var sheet = await Client().ReadAsync(gift.Code.Value, viewer: null, CancellationToken.None);

        Assert.Equal(GiftView.Offer, sheet.View);
        Assert.Null(sheet.Gift!.GiverName);
        Assert.Equal(("Марія", "Більше руху"), (sheet.Gift.RecipientName, sheet.Gift.Wish));
    }

    [Theory]
    [InlineData("not-a-code")]
    [InlineData("abcdefghij0123456789AB")]
    public async Task ACodeNoGiftHas_IsUnknown(string code)
    {
        var client = Client();

        Assert.Equal(GiftSheet.Unknown, await client.ReadAsync(code, _recipient, CancellationToken.None));
        Assert.Equal(GiftSheet.Unknown, await client.ActivateAsync(code, _recipient, CancellationToken.None));
        await AssertNothingWasMade();
    }

    [Fact]
    public async Task Activating_MakesTheRecipientsClient_AndTheMembership_OnTheSpacesDay()
    {
        var gift = Sold();
        Membership? made = null;
        await _memberships.AddAsync(Arg.Do<Membership>(m => made = m), Arg.Any<CancellationToken>());

        var sheet = await Client().ActivateAsync(gift.Code.Value, _recipient, CancellationToken.None);

        Assert.Equal(GiftView.Activated, sheet.View);
        var client = Assert.Single(_added);
        Assert.Equal((_space, _recipient), (client.TenantId, client.LinkedActorId!.Value));
        Assert.Equal(client.Id.Value, made!.ClientId.Value);
        Assert.Equal(GiftState.Activated, gift.State);
        Assert.Equal(_recipient, gift.ActivatedBy);
        Assert.Equal(new DateOnly(2027, 1, 7), made.ValidFromDate);
        await _memberships.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheSameRecipientReadsTheirOwn_AndAnyoneElseReadsTaken()
    {
        var gift = Sold();
        gift.Activate(_recipient, MembershipId.New(), Pressed.AddDays(-1));
        var client = Client();

        Assert.Equal(GiftView.Mine, (await client.ReadAsync(gift.Code.Value, _recipient, CancellationToken.None)).View);
        Assert.Equal(GiftView.Taken, (await client.ActivateAsync(gift.Code.Value, PlatformActorId.New(), CancellationToken.None)).View);
        Assert.Equal(GiftView.Taken, (await client.ReadAsync(gift.Code.Value, viewer: null, CancellationToken.None)).View);
        await AssertNothingWasMade();
    }

    [Fact]
    public async Task APastDateOrARefundedGift_CannotBeActivated_AndMakesNoClient()
    {
        var late = Sold();
        late.Expire(late.ValidUntil.AddDays(1));
        var refunded = Sold();
        refunded.Refund(Pressed);
        var client = Client();

        Assert.Equal(GiftView.Refunded, (await client.ActivateAsync(refunded.Code.Value, _recipient, CancellationToken.None)).View);
        Assert.Equal(GiftView.Expired, (await client.ActivateAsync(late.Code.Value, _recipient, CancellationToken.None)).View);
        await AssertNothingWasMade();
    }

    [Fact]
    public async Task ASuspendedSpace_IsRefused_AndTheGiftStays()
    {
        var gift = Sold();
        _tenant.Suspend("operator", "The subscription has not been paid since October", Pressed);

        var sheet = await Client().ActivateAsync(gift.Code.Value, _recipient, CancellationToken.None);

        Assert.Equal(GiftView.Blocked, sheet.View);
        Assert.True(sheet.Gift!.SpaceSuspended);
        Assert.Equal(GiftState.Issued, gift.State);
        await AssertNothingWasMade();
    }

    [Fact]
    public async Task ABlockedClient_IsRefused_OnTheFirstRead()
    {
        var gift = Sold();
        var blocked = BlockedRecord(_recipient);
        _clients.FindByLinkedActorAsync(_space, _recipient, Arg.Any<CancellationToken>()).Returns(blocked);
        var client = Client();

        var read = await client.ReadAsync(gift.Code.Value, _recipient, CancellationToken.None);
        Assert.Equal((GiftView.Blocked, false), (read.View, read.Gift!.SpaceSuspended));
        Assert.Equal(GiftView.Blocked, (await client.ActivateAsync(gift.Code.Value, _recipient, CancellationToken.None)).View);
        Assert.Equal(GiftState.Issued, gift.State);
        await AssertNothingWasMade();
    }

    // The space blocked a record it typed in itself: the purchase path would bind the account to it by e-mail, which the aggregate refuses.
    [Fact]
    public async Task ABlockedRecordUnderTheAccountsEmail_IsRefused_AndNotLinked()
    {
        var gift = Sold();
        var blocked = BlockedRecord(linked: null);
        _clients.FindByEmailAsync(_space, "actor@example.com", Arg.Any<CancellationToken>()).Returns(blocked);

        var sheet = await Client().ActivateAsync(gift.Code.Value, _recipient, CancellationToken.None);

        Assert.Equal(GiftView.Blocked, sheet.View);
        Assert.Null(blocked.LinkedActorId);
        Assert.Equal(GiftState.Issued, gift.State);
        await AssertNothingWasMade();

        // And the page says so before the press, once the account's CONFIRMED e-mail is read.
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"), email: "actor@example.com");
        user.EmailConfirmed = true;
        _users.FindByIdAsync(_recipient.Value.ToString()).Returns(user);
        Assert.Equal(GiftView.Blocked, (await Client().ReadAsync(gift.Code.Value, _recipient, CancellationToken.None)).View);
    }

    // #12190 (#11606) — an address typed into the account and never confirmed is nobody's: it does not tie the account to the space's record under it.
    [Fact]
    public async Task ABlockedRecordUnderAnUnconfirmedEmail_DoesNotBlockTheRead()
    {
        var gift = Sold();
        _clients.FindByEmailAsync(_space, "actor@example.com", Arg.Any<CancellationToken>()).Returns(BlockedRecord(linked: null));
        _users.FindByIdAsync(_recipient.Value.ToString())
            .Returns(FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"), email: "actor@example.com"));

        Assert.Equal(GiftView.Offer, (await Client().ReadAsync(gift.Code.Value, _recipient, CancellationToken.None)).View);
        await _clients.DidNotReceive().FindByEmailAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARecordUnderTheAccountsEmail_BoundToAnotherAccount_IsForTheSpaceToSettle()
    {
        var gift = Sold();
        var theirs = FlowOS.Modules.CRM.Domain.Aggregates.Client.CreateLinked(_space, PlatformActorId.New(), "actor@example.com", "Марія", null, null);
        _clients.FindByEmailAsync(_space, "actor@example.com", Arg.Any<CancellationToken>()).Returns(theirs);

        var sheet = await Client().ActivateAsync(gift.Code.Value, _recipient, CancellationToken.None);

        Assert.Equal(GiftView.Blocked, sheet.View);
        Assert.NotEqual(_recipient, theirs.LinkedActorId);
        Assert.Equal(GiftState.Issued, gift.State);
        await AssertNothingWasMade();
    }

    // Two first presses both create the recipient's record: the database refuses the second, which then reads the first.
    [Fact]
    public async Task LosingTheRaceToCreateTheClient_ReadsTheWinners()
    {
        var gift = Sold();
        var winner = FlowOS.Modules.CRM.Domain.Aggregates.Client.CreateLinked(_space, _recipient, "actor@example.com", "Марія", null, null);
        var created = false;
        _clients.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            created = true;
            return Task.FromException(new DbUpdateException("taken", new PostgresException("duplicate", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation)));
        });
        _clients.FindByLinkedActorAsync(_space, _recipient, Arg.Any<CancellationToken>()).Returns(_ => created ? winner : null);
        _clients.FindAsync(winner.Id, _space, Arg.Any<CancellationToken>()).Returns(winner);
        Membership? made = null;
        await _memberships.AddAsync(Arg.Do<Membership>(m => made = m), Arg.Any<CancellationToken>());

        var sheet = await Client().ActivateAsync(gift.Code.Value, _recipient, CancellationToken.None);

        Assert.Equal(GiftView.Activated, sheet.View);
        Assert.Equal(winner.Id.Value, made!.ClientId.Value);
    }

    [Fact]
    public async Task SpentWhileThePersonWasPressing_SaysWhatItIsNow()
    {
        var gift = Sold();
        _clients.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            gift.Activate(PlatformActorId.New(), MembershipId.New(), Pressed);
            return Task.CompletedTask;
        });

        var sheet = await Client().ActivateAsync(gift.Code.Value, _recipient, CancellationToken.None);

        Assert.Equal(GiftView.Taken, sheet.View);
        await _memberships.DidNotReceive().AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AStoreThatFails_IsAnError_NotAState()
    {
        var gift = Sold();
        _memberships.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Client().ActivateAsync(gift.Code.Value, _recipient, CancellationToken.None));
    }
}
