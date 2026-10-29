// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Errors;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #8645 — «Ви ввійшли як» on /error/403 shows the masked phone once. A phone sign-up stores the whole number as the
// profile name until a real one is set, and that placeholder must count as no name.
public sealed class ErrorPageIdentityClientTests
{
    private const string Phone = "+380501234567";

    [Fact]
    public async Task ANameThatIsTheAccountsOwnPhone_IsNoName_AndTheMaskedPhoneIsShownOnce()
    {
        var identity = await GetAsync(Phone);

        Assert.NotNull(identity);
        Assert.DoesNotContain("50123", identity.DisplayName);
        Assert.Contains("67", identity.DisplayName);
        Assert.Null(identity.PhoneMasked);
    }

    [Fact]
    public async Task APlaceholderWithoutThePlus_IsStillTheOwnPhone()
    {
        var identity = await GetAsync("380501234567");

        Assert.NotNull(identity);
        Assert.Null(identity.PhoneMasked);
    }

    [Fact]
    public async Task ARealName_IsShownBesideTheMaskedPhone()
    {
        var identity = await GetAsync("Olena Koval");

        Assert.NotNull(identity);
        Assert.Equal("Olena Koval", identity.DisplayName);
        Assert.NotNull(identity.PhoneMasked);
    }

    [Fact]
    public async Task AnotherNumberAsTheName_IsKept()
    {
        var identity = await GetAsync("+380671112233");

        Assert.NotNull(identity);
        Assert.Equal("+380671112233", identity.DisplayName);
    }

    [Fact]
    public async Task APersonWithAPhoto_CarriesItsMediaRef_AndOneWithoutCarriesNone()
    {
        var withPhoto = await GetAsync("Олена Коваль", "avatars/olena.jpg");
        var without = await GetAsync("Олена Коваль");

        Assert.Equal("avatars/olena.jpg", withPhoto!.AvatarRef);
        Assert.Null(without!.AvatarRef);
    }

    private static async Task<SignedInIdentity?> GetAsync(string profileName, string? avatarRef = null)
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(Phone));
        var users = Substitute.For<UserManager<FlowOSUser>>(
            Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.FindByIdAsync(user.Id.ToString()).Returns(user);

        var students = Substitute.For<IStudentClient>();
        students.GetOwnProfileAsync(new PlatformActorId(user.Id), Arg.Any<CancellationToken>())
            .Returns(new StudentProfileDto(Guid.NewGuid(), user.Id, profileName, "Active", [], false, null, new DateTimeOffset(2026, 10, 26, 12, 0, 0, TimeSpan.Zero)));

        var avatars = Substitute.For<FlowOS.Web.Profile.IPersonAvatarClient>();
        avatars.GetAsync(new PlatformActorId(user.Id), Arg.Any<CancellationToken>()).Returns(avatarRef);

        var factory = new ServiceCollection()
            .AddScoped(_ => users)
            .AddScoped(_ => students)
            .AddScoped(_ => avatars)
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();

        return await new ErrorPageIdentityClient(factory).GetAsync(user.Id, CancellationToken.None);
    }
}
