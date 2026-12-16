// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Web.Booking;
using FlowOS.Web.Legal;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// DEC-324 (D38-L2) — whom the announcement of a newer legal version reaches. The store is EF's in-memory provider (as in AccountKeyIsThePhoneTests), which is enough for
// a filter over the accounts table; it says nothing about the real database: the creation time is a database column default, so here every account carries none and counts as older than the announcement (the same as an account from before the column).
// The «born after the announcement is not told» half is therefore not proved here.
public sealed class LegalVersionAnnouncedRecipientResolverTests : IClassFixture<AccountKeyWebFactory>
{
    private readonly AccountKeyWebFactory _factory;

    public LegalVersionAnnouncedRecipientResolverTests(AccountKeyWebFactory factory) => _factory = factory;

    private static async Task<Guid> AddAsync(UserManager<FlowOSUser> users, FlowOSUser user)
    {
        var result = await users.CreateAsync(user);
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
        return user.Id;
    }

    [Fact]
    public async Task OnlyAConfirmedAddress_ThatAgreedToTheVersionInForce_AndExistedBeforeTheAnnouncement_IsTold()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();

        var agreed = await AddAsync(users, FlowOSUser.CreateEmailKeyedUser($"agreed-{Guid.NewGuid():N}@example.com"));
        var askedAgain = await AddAsync(users, FlowOSUser.CreateEmailKeyedUser($"asked-{Guid.NewGuid():N}@example.com"));
        var unconfirmed = await AddAsync(users, FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380503330003"), $"unconfirmed-{Guid.NewGuid():N}@example.com"));

        var standing = Substitute.For<IPlatformConsentStanding>();
        standing.AsksAgainAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(ci.Arg<PlatformActorId>().Value == askedAgain));
        var resolver = new LegalVersionAnnouncedRecipientResolver(db, standing);

        var told = await resolver.ResolveAsync(new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero), CancellationToken.None);

        Assert.Contains(new PlatformActorId(agreed), told);
        Assert.DoesNotContain(new PlatformActorId(askedAgain), told);
        Assert.DoesNotContain(new PlatformActorId(unconfirmed), told);

    }
}
