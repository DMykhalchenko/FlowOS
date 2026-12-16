using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Telegram;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// DEC-295 item 1 (#7538, D33-S1) — any way to sign in but the last can be removed. The unlink doors used to count only external logins and a
// password, so a person with a phone could not unlink Google and the Telegram binding had no guard at all.
public sealed class SignInWaysRemovalTests(SignInWaysWebFactory factory) : IClassFixture<SignInWaysWebFactory>
{
    private readonly SignInWaysWebFactory _factory = factory.ResetPlatformStore();

    [Fact]
    public async Task Google_AsTheOnlyWay_IsNotUnlinked()
    {
        var userId = await SeedUserAsync(phoneConfirmed: false, google: true, withPassword: false);

        var location = await UnlinkAsync("/account/unlink-google", userId);

        Assert.Contains("error=last_credential", location);
        Assert.True(await HasLoginAsync(userId, "Google"));
    }

    [Fact]
    public async Task Google_BesideAConfirmedPhone_IsUnlinked()
    {
        var userId = await SeedUserAsync(phoneConfirmed: true, google: true, withPassword: false);

        var location = await UnlinkAsync("/account/unlink-google", userId);

        Assert.Contains("success=unlinked", location);
        Assert.False(await HasLoginAsync(userId, "Google"));
    }

    [Fact]
    public async Task Google_BesideAnActiveTelegramBinding_IsUnlinked()
    {
        var userId = await SeedUserAsync(phoneConfirmed: false, google: true, withPassword: false);
        _factory.TelegramBoundFor(userId);

        var location = await UnlinkAsync("/account/unlink-google", userId);

        Assert.Contains("success=unlinked", location);
    }

    [Fact]
    public async Task Facebook_AsTheOnlyWay_IsNotUnlinked_ButBesideAPasswordIs()
    {
        var onlyWay = await SeedUserAsync(phoneConfirmed: false, facebook: true, withPassword: false);
        var withPassword = await SeedUserAsync(phoneConfirmed: false, facebook: true, withPassword: true);

        Assert.Contains("error=last_credential", await UnlinkAsync("/account/unlink-facebook", onlyWay));
        Assert.Contains("success=facebook_unlinked", await UnlinkAsync("/account/unlink-facebook", withPassword));
    }

    // The Telegram binding is a way in too: the last one is refused with the dotted key, and nothing is revoked.
    [Fact]
    public async Task Telegram_AsTheOnlyWay_IsNotDisconnected()
    {
        var userId = await SeedUserAsync(phoneConfirmed: false);
        var binding = _factory.TelegramBoundFor(userId);

        using var scope = _factory.Services.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<IPlatformTelegramVerificationClient>();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.DisconnectAsync(PlatformActorId.From(userId), CancellationToken.None));

        Assert.Equal(SignInWays.LastWayKey, ex.Message);
        Assert.Null(binding.RevokedAtUtc);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Telegram_BesideAnotherWay_IsDisconnected(bool phoneConfirmed, bool google)
    {
        var userId = await SeedUserAsync(phoneConfirmed, google: google);
        var binding = _factory.TelegramBoundFor(userId);

        using var scope = _factory.Services.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<IPlatformTelegramVerificationClient>();

        Assert.True(await client.DisconnectAsync(PlatformActorId.From(userId), CancellationToken.None));
        Assert.NotNull(binding.RevokedAtUtc);
    }

    // DEC-432 / D52-X63j (#12166) — an account born by its Telegram id keeps that way: a confirmed phone beside it does not make it removable,
    // and the refusal is the server's, not a hidden button.
    [Fact]
    public async Task Telegram_AsTheKeyOfTheAccount_IsNotDisconnected_EvenBesideAConfirmedPhone()
    {
        var userId = await SeedTelegramKeyedUserAsync(phoneConfirmed: true);
        var binding = _factory.TelegramBoundFor(userId);

        using var scope = _factory.Services.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<IPlatformTelegramVerificationClient>();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.DisconnectAsync(PlatformActorId.From(userId), CancellationToken.None));

        Assert.Equal(SignInWays.PrimaryWayKey, ex.Message);
        Assert.Null(binding.RevokedAtUtc);
    }

    [Fact]
    public async Task Google_OnATelegramKeyedAccount_IsUnlinked()
    {
        var userId = await SeedTelegramKeyedUserAsync(phoneConfirmed: false, google: true);
        _factory.TelegramBoundFor(userId);

        var location = await UnlinkAsync("/account/unlink-google", userId);

        Assert.Contains("success=unlinked", location);
        Assert.False(await HasLoginAsync(userId, "Google"));
    }

    // D52-X63k (#12166) — an account created with Google keeps Google: refused at the door even beside Facebook, which can go.
    [Fact]
    public async Task Google_OnAnAccountCreatedWithIt_IsNotUnlinked_ButFacebookBesideItIs()
    {
        var userId = await SeedEmailKeyedUserAsync(SignInWay.Google, google: true, facebook: true);

        Assert.Contains("error=primary_way", await UnlinkAsync("/account/unlink-google", userId));
        Assert.True(await HasLoginAsync(userId, "Google"));

        Assert.Contains("success=facebook_unlinked", await UnlinkAsync("/account/unlink-facebook", userId));
    }

    // An e-mail-keyed account born before the way was recorded: one provider login and no password is that provider.
    [Fact]
    public async Task Facebook_OnAnUnrecordedAccountItAloneOpens_IsThePrimaryWay()
    {
        var userId = await SeedEmailKeyedUserAsync(signedUpWith: null, facebook: true);
        _factory.TelegramBoundFor(userId);

        Assert.Contains("error=primary_way", await UnlinkAsync("/account/unlink-facebook", userId));
        Assert.True(await HasLoginAsync(userId, "Facebook"));
    }

    private async Task<Guid> SeedEmailKeyedUserAsync(SignInWay? signedUpWith, bool google = false, bool facebook = false)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = FlowOSUser.CreateEmailKeyedUser($"born-{Guid.NewGuid():N}@flowos.local", signedUpWith: signedUpWith);
        Assert.True((await userManager.CreateAsync(user)).Succeeded);
        if (google)
            Assert.True((await userManager.AddLoginAsync(user, new UserLoginInfo("Google", "g-" + user.Id, "Google"))).Succeeded);
        if (facebook)
            Assert.True((await userManager.AddLoginAsync(user, new UserLoginInfo("Facebook", "f-" + user.Id, "Facebook"))).Succeeded);
        return user.Id;
    }

    private static long _telegramKeys = 7_120_300_000;

    private async Task<Guid> SeedTelegramKeyedUserAsync(bool phoneConfirmed, bool google = false)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = FlowOSUser.CreateTelegramKeyedUser(Interlocked.Increment(ref _telegramKeys));
        if (phoneConfirmed)
        {
            user.PhoneNumber = SeedPhones.For(user.UserName!).Value;
            user.PhoneNumberConfirmed = true;
        }

        var created = await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        if (google)
            Assert.True((await userManager.AddLoginAsync(user, new UserLoginInfo("Google", "g-" + user.Id, "Google"))).Succeeded);

        return user.Id;
    }

    private async Task<string> UnlinkAsync(string path, Guid userId)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new FormUrlEncodedContent([]) };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());

        var response = await client.SendAsync(request);

        return response.Headers.Location?.OriginalString ?? string.Empty;
    }

    private async Task<bool> HasLoginAsync(Guid userId, string provider)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        return (await userManager.GetLoginsAsync(user!)).Any(l => l.LoginProvider == provider);
    }

    private async Task<Guid> SeedUserAsync(bool phoneConfirmed, bool google = false, bool facebook = false, bool withPassword = false)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var email = $"ways-{Guid.NewGuid():N}@flowos.local";
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = true;
        user.PhoneNumberConfirmed = phoneConfirmed;

        var created = withPassword ? await userManager.CreateAsync(user, "Correct-Horse-9!") : await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        if (google)
            Assert.True((await userManager.AddLoginAsync(user, new UserLoginInfo("Google", "g-" + user.Id, "Google"))).Succeeded);
        if (facebook)
            Assert.True((await userManager.AddLoginAsync(user, new UserLoginInfo("Facebook", "f-" + user.Id, "Facebook"))).Succeeded);

        return user.Id;
    }
}

// The platform store is in memory in this host and the Telegram one is not reachable, so the binding lookup is the one thing replaced.
public sealed class SignInWaysWebFactory : SocialLinkWebFactory
{
    private readonly Dictionary<Guid, PlatformTelegramBinding> _telegramBound = [];

    public PlatformTelegramBinding TelegramBoundFor(Guid userId)
    {
        var now = new DateTimeOffset(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);
        var binding = PlatformTelegramBinding.Issue(PlatformActorId.From(userId), "code" + userId.ToString("N")[..8], now);
        binding.Activate(telegramUserId: 9_000_000_000L + _telegramBound.Count, telegramChatId: 9_000_000_000L + _telegramBound.Count, now);
        _telegramBound[userId] = binding;
        return binding;
    }

    private List<PlatformTelegramBinding> Active(Guid userId) =>
        _telegramBound.TryGetValue(userId, out var binding) && binding.RevokedAtUtc is null ? [binding] : [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            var bindings = Substitute.For<IPlatformTelegramBindingRepository>();
            bindings.HasActiveBindingAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult(Active(call.Arg<PlatformActorId>().Value).Count > 0));
            bindings.ListActiveByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult<IReadOnlyList<PlatformTelegramBinding>>(Active(call.Arg<PlatformActorId>().Value)));
            services.AddScoped(_ => bindings);
            services.AddScoped<IUserStore<FlowOSUser>, StoreWithoutPasskeyList>();
        });
    }
}

// #11153 — these accounts hold no passkey, and the in-memory provider cannot read the passkey document: on .NET 10 the list read throws
// NotSupportedException, which the reader takes as none; on .NET 11 it throws KeyNotFoundException. The real read is proven on PostgreSQL
// (PasskeyStoreOnPostgresTests).
internal sealed class StoreWithoutPasskeyList(PlatformDbContext context, IdentityErrorDescriber describer)
    : UserStore<FlowOSUser, FlowOSRole, PlatformDbContext, Guid, IdentityUserClaim<Guid>, IdentityUserRole<Guid>, IdentityUserLogin<Guid>,
        IdentityUserToken<Guid>, IdentityRoleClaim<Guid>, IdentityUserPasskey<Guid>>(context, describer)
{
    public override Task<IList<UserPasskeyInfo>> GetPasskeysAsync(FlowOSUser user, CancellationToken cancellationToken) =>
        Task.FromResult<IList<UserPasskeyInfo>>([]);
}
