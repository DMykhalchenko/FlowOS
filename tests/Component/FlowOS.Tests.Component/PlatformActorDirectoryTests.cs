using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #12862 — what CRM is told about an actor before it releases a client's link to it: a live account exists, a missing row and a deleted one are gone.
public sealed class PlatformActorDirectoryTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private static IPlatformActorDirectory Directory(PlatformActorId actor, FlowOSUser? account)
    {
        var users = Substitute.For<UserManager<FlowOSUser>>(
            Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.FindByIdAsync(actor.Value.ToString()).Returns(account);
        var services = new ServiceCollection().AddScoped(_ => users).BuildServiceProvider();
        return new PlatformActorDirectory(services.GetRequiredService<IServiceScopeFactory>());
    }

    [Fact]
    public async Task ALiveAccount_Exists()
    {
        var actor = PlatformActorId.New();
        var directory = Directory(actor, FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671234567")));

        Assert.True(await directory.ExistsAsync(actor, CancellationToken.None));
    }

    [Fact]
    public async Task ARowThatIsNotThere_IsGone()
    {
        var actor = PlatformActorId.New();

        Assert.False(await Directory(actor, null).ExistsAsync(actor, CancellationToken.None));
    }

    [Fact]
    public async Task ADeletedAccount_IsGone()
    {
        var actor = PlatformActorId.New();
        var account = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671234567"));
        account.EraseForDeletion(Anchor);

        Assert.False(await Directory(actor, account).ExistsAsync(actor, CancellationToken.None));
    }
}
