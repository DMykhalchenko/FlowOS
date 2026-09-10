// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5147 — the Test Plan's own claim: "PhoneNumberConfirmed stays false until the correct code is
/// supplied, and flips true on a correct one." Proved against the REAL <see cref="UserManager{TUser}"/>
/// pipeline (the same one sign-in relies on), not a unit test's fake — <c>PhoneNumberConfirmed</c> is an
/// ASP.NET Core Identity property this feature never declares itself, so nothing but Identity's own
/// <c>UpdateAsync</c> proves the flip actually persists.
/// </summary>
/// <remarks>
/// In-memory EF, same reasoning <see cref="AccountKeyWebFactory"/> documents for itself: nothing here
/// depends on a real unique index or a concurrency race, only on the state transition Identity performs
/// when <see cref="AccountPhoneConfirmationService"/> calls it — a real PostgreSQL proves nothing more
/// about that transition than the in-memory provider already does.
/// </remarks>
public sealed class PhoneVerificationConfirmFlowTests : IClassFixture<PhoneOtpWebFactory>
{
    private readonly PhoneOtpWebFactory _factory;
    public PhoneVerificationConfirmFlowTests(PhoneOtpWebFactory factory) => _factory = factory;

    [Fact]
    public async Task ConfirmedCode_FlipsPhoneNumberConfirmed_ForAnExistingAccount()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var send = scope.ServiceProvider.GetRequiredService<SendPhoneVerificationCodeHandler>();
        var verify = scope.ServiceProvider.GetRequiredService<VerifyPhoneVerificationCodeHandler>();

        const string rawPhone = "+380671110022";
        var key = AccountPhoneKey.Create(rawPhone);
        var created = await users.CreateAsync(FlowOSUser.CreatePlatformUser(key));
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        var before = await users.FindByNameAsync(key.Value);
        Assert.False(before!.PhoneNumberConfirmed);

        await send.HandleAsync(new SendPhoneVerificationCodeCommand(rawPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None);
        var issuedCode = _factory.FakeSender.LastSentText!;
        // The SMS body carries other words around the code; the code is the only run of six digits in it.
        var code = System.Text.RegularExpressions.Regex.Match(issuedCode, @"\d{6}").Value;
        Assert.NotEmpty(code);

        var confirmedKey = await verify.HandleAsync(
            new VerifyPhoneVerificationCodeCommand(rawPhone, code), CancellationToken.None);
        Assert.Equal(key, confirmedKey);

        var after = await users.FindByNameAsync(key.Value);
        Assert.True(after!.PhoneNumberConfirmed);
    }

    /// <summary>
    /// #5557 — the account this door resolves by <c>UserName</c> (B, phone-keyed) is not the only one
    /// that can hold this number: an account predating #5135 (A, email-keyed) can already have it
    /// CONFIRMED in <c>PhoneNumber</c>. A correct code for B must not flip B's own
    /// <c>PhoneNumberConfirmed</c> in that case — doing so manufactures the very two-confirmed-accounts
    /// split the sign-in doors' own post-check (#5520) exists to refuse, and it does so even though the
    /// caller's post-check then refuses the door anyway, leaving the split behind for nothing.
    /// </summary>
    [Fact]
    public async Task AConfirmedCode_DoesNotConfirmAnAccountWhenAnotherAlreadyHoldsTheNumberConfirmed()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var send = scope.ServiceProvider.GetRequiredService<SendPhoneVerificationCodeHandler>();
        var verify = scope.ServiceProvider.GetRequiredService<VerifyPhoneVerificationCodeHandler>();

        const string rawPhone = "+380671110055";
        var key = AccountPhoneKey.Create(rawPhone);

        // Account A — pre-#5135 shape: email-shaped UserName, this number already CONFIRMED in
        // PhoneNumber. Created directly rather than through a door, matching how #5557's prod shape
        // predates every guard that would refuse creating it today.
        var accountA = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671110066"), "legacy-a@example.com");
        accountA.UserName = "legacy-a@example.com";
        accountA.PhoneNumber = key.Value;
        accountA.PhoneNumberConfirmed = true;
        var createdA = await users.CreateAsync(accountA);
        Assert.True(createdA.Succeeded, string.Join("; ", createdA.Errors.Select(e => e.Description)));

        // Account B — phone-keyed, unconfirmed. This is the account the door below resolves.
        var createdB = await users.CreateAsync(FlowOSUser.CreatePlatformUser(key));
        Assert.True(createdB.Succeeded, string.Join("; ", createdB.Errors.Select(e => e.Description)));

        await send.HandleAsync(new SendPhoneVerificationCodeCommand(rawPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None);
        var issuedCode = _factory.FakeSender.LastSentText!;
        var code = System.Text.RegularExpressions.Regex.Match(issuedCode, @"\d{6}").Value;
        Assert.NotEmpty(code);

        // The code IS correct, and the handler still succeeds — it proves the code, not the write.
        var confirmedKey = await verify.HandleAsync(
            new VerifyPhoneVerificationCodeCommand(rawPhone, code), CancellationToken.None);
        Assert.Equal(key, confirmedKey);

        var accountBAfter = await users.FindByNameAsync(key.Value);
        Assert.False(accountBAfter!.PhoneNumberConfirmed);
    }

    [Fact]
    public async Task AWrongCode_LeavesPhoneNumberConfirmedFalse()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var send = scope.ServiceProvider.GetRequiredService<SendPhoneVerificationCodeHandler>();
        var verify = scope.ServiceProvider.GetRequiredService<VerifyPhoneVerificationCodeHandler>();

        const string rawPhone = "+380671110033";
        var key = AccountPhoneKey.Create(rawPhone);
        await users.CreateAsync(FlowOSUser.CreatePlatformUser(key));

        await send.HandleAsync(new SendPhoneVerificationCodeCommand(rawPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            verify.HandleAsync(new VerifyPhoneVerificationCodeCommand(rawPhone, "000000"), CancellationToken.None));

        var after = await users.FindByNameAsync(key.Value);
        Assert.False(after!.PhoneNumberConfirmed);
    }

    /// <summary>
    /// #5147 — caught in review (Zenbook) before merge: <c>Verify</c> throws SYNCHRONOUSLY on a wrong
    /// code, and the handler used to call <c>SaveChangesAsync</c> only AFTER that call — so the
    /// <c>AttemptCount</c> increment <c>Verify</c> makes in memory was discarded the instant it threw,
    /// and the ceiling that exists specifically because a 6-digit code is brute-forceable never actually
    /// engaged. A unit test using <c>FakePhoneVerificationCodeRepository</c> could not have caught this —
    /// its <c>List</c> holds the SAME tracked reference regardless of whether <c>SaveChangesAsync</c> was
    /// called, so a mutation "persists" whether or not persistence code runs at all. This test uses a
    /// FRESH scope — a fresh <c>PlatformDbContext</c>, no shared identity map — for the read-back, which
    /// is the one thing that actually distinguishes "changed in memory" from "changed in storage".
    /// </summary>
    [Fact]
    public async Task AWrongGuess_StillCountsAgainstTheAttemptCeiling_WhenReadBackFromAFreshScope()
    {
        const string rawPhone = "+380671110044";
        var key = AccountPhoneKey.Create(rawPhone);

        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            await users.CreateAsync(FlowOSUser.CreatePlatformUser(key));

            var send = scope.ServiceProvider.GetRequiredService<SendPhoneVerificationCodeHandler>();
            await send.HandleAsync(new SendPhoneVerificationCodeCommand(rawPhone, PhoneOtpPurpose.PhoneOwnership), CancellationToken.None);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var verify = scope.ServiceProvider.GetRequiredService<VerifyPhoneVerificationCodeHandler>();
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                verify.HandleAsync(new VerifyPhoneVerificationCodeCommand(rawPhone, "000000"), CancellationToken.None));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IPhoneVerificationCodeRepository>();
            var stored = await repository.FindLatestAsync(key, PhoneOtpPurpose.PhoneOwnership, CancellationToken.None);

            Assert.NotNull(stored);
            Assert.Equal(1, stored!.AttemptCount);
        }
    }
}

public sealed class PhoneOtpWebFactory : WebApplicationFactory<Program>
{
    private readonly string _platformDbName = "platform-phone-otp-" + Guid.NewGuid().ToString("N");
    public FakeSmsSender FakeSender { get; } = new();

    private static readonly Dictionary<string, string?> FakeConnectionStrings =
        new[]
        {
            "Platform", "Attendance", "Booking", "CRM", "ContentHub", "Gamification", "Integrations",
            "LearningPaths", "Memberships", "Notifications", "Payments", "Scheduling", "Shop", "Telegram"
        }.ToDictionary(
            module => $"ConnectionStrings:{module}",
            _ => (string?)"Host=localhost;Database=test;Username=flowos;Password=flowos_dev");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));

        builder.ConfigureTestServices(services =>
        {
            var dbContextDescriptors = services
                .Where(d => d.ServiceType == typeof(PlatformDbContext)
                            || (d.ServiceType.IsGenericType
                                && d.ServiceType.GetGenericArguments() is [var arg]
                                && arg == typeof(PlatformDbContext)))
                .ToList();
            foreach (var descriptor in dbContextDescriptors)
                services.Remove(descriptor);

            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            services.AddDbContext<PlatformDbContext>(options => options
                .UseInMemoryDatabase(_platformDbName)
                .UseInternalServiceProvider(inMemoryProvider));

            // TurboSmsSender is unconfigured in the test environment (no TurboSms__ApiKey) — swapped for
            // a fake that always "sends", so the confirm flow can be proved without a real credential or
            // a real network call, per this repo's "a fake, not a mock" rule for an HTTP-boundary port.
            var smsDescriptors = services.Where(d => d.ServiceType == typeof(ISmsSender)).ToList();
            foreach (var descriptor in smsDescriptors)
                services.Remove(descriptor);
            services.AddSingleton<ISmsSender>(FakeSender);
        });
    }
}

public sealed class FakeSmsSender : ISmsSender
{
    public bool IsConfigured => true;
    public string? LastSentText { get; private set; }

    public Task<bool> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        LastSentText = message.Text;
        return Task.FromResult(true);
    }

    // The sender is a singleton in the host, and a host is now shared by a whole test class (#5256),
    // so "nothing was sent" has to mean "nothing was sent BY THIS TEST".
    public void Reset() => LastSentText = null;
}
