// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12080 (review of #12131) — the host's «Подарунки» name a gift's buyer from the space's client record; an erased record has no name to give, so the row reads as an unknown client, never «[erased] [erased]».
public sealed class MembershipAdminClientGiftBuyerTests
{
    private static readonly DateTimeOffset Paid = new(2099, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Paid.AddDays(1);
    }

    private MembershipAdminClient Client() => new(new ServiceCollection()
        .AddSingleton(_gifts)
        .AddSingleton(_purchases)
        .AddSingleton(_clients)
        .AddSingleton<TimeProvider>(new Clock())
        .AddScoped<GetUnactivatedGiftsQueryHandler>()
        .AddScoped<GetClientsByIdsQueryHandler>()
        .BuildServiceProvider()
        .GetRequiredService<IServiceScopeFactory>());

    [Theory]
    [InlineData(false, "Олена Коваль")]
    [InlineData(true, null)]
    public async Task AnOpenGift_IsNamedByItsBuyersRecord_UnlessTheRecordWasErased(bool erased, string? shown)
    {
        var buyer = FlowOS.Modules.CRM.Domain.Aggregates.Client.Create(_space, "Олена", "Коваль", "olena@example.com", gdprConsentGiven: true);
        if (erased)
            buyer.Erase(Paid);
        var purchase = MembershipPurchase.RequestGift(
            MembershipPlan.Create(_space, "8 занять", 8, false, 30, 160_000, giftValidMonths: 6), new MembershipClientId(buyer.Id.Value), PlatformActorId.New(), "Марія", null, Paid);
        var gift = purchase.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid);
        _gifts.GetUnactivatedAsync(_space, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([gift]);
        _purchases.GetByIdsAsync(_space, Arg.Any<IReadOnlyCollection<MembershipPurchaseId>>(), Arg.Any<CancellationToken>()).Returns([purchase]);
        _clients.GetByIdsAsync(_space, Arg.Any<IReadOnlyCollection<ClientId>>(), Arg.Any<CancellationToken>()).Returns([buyer]);

        var row = Assert.Single(await Client().GetUnactivatedGiftsAsync(_space, CancellationToken.None));

        Assert.Equal(shown, row.BuyerName);
    }
}
