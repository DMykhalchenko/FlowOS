// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-V2 (#11042) — the line under a class a student is about to book, and the optional «Телефон для простору».
public sealed class BookingContactClientTests
{
    private static readonly PlatformActorId Student = PlatformActorId.New();
    private const string Typed = "+380501112233";

    private static (BookingContactClient Client, UserManager<FlowOSUser> Users) Build(
        bool flagOn = true, StudentProfile? profile = null, FlowOSUser? account = null, FlowOSUser? holderOfTheNumber = null)
    {
        var profiles = Substitute.For<IStudentProfileRepository>();
        profiles.FindByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(profile);
        var users = Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.FindByIdAsync(Arg.Any<string>()).Returns(account);
        users.FindByNameAsync(Arg.Any<string>()).Returns(holderOfTheNumber);
        users.UpdateAsync(Arg.Any<FlowOSUser>()).Returns(IdentityResult.Success);

        var services = new ServiceCollection();
        services.AddSingleton(profiles);
        services.AddSingleton(users);
        services.AddScoped<GetStudentProfileHandler>();
        var gate = flagOn ? (IReleaseFlagGate)new OnlyReleaseFlagGate(ReleaseFlags.AccountSpaceContactSharing) : new OffReleaseFlagGate();
        return (new BookingContactClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), gate), users);
    }

    private static FlowOSUser AccountWithPhone(string phone = "+380671234567")
    {
        Assert.True(AccountPhoneKey.TryCreate(phone, out var key));
        return FlowOSUser.CreatePlatformUser(key);
    }

    private static FlowOSUser AccountWithoutPhone()
    {
        var user = AccountWithPhone();
        Assert.True(AccountPhoneKey.TryCreate("+380671234567", out var key));
        user.ReleaseClaimedPhone(key);
        return user;
    }

    [Fact]
    public async Task WithTheFlagOff_ThereIsNoLine()
    {
        var (client, _) = Build(flagOn: false, account: AccountWithPhone());

        var line = await client.GetAsync(Student, "Дихання", "Марія", CancellationToken.None);

        Assert.False(line.Show);
    }

    [Fact]
    public async Task WithNeitherASpaceNorATeacher_ThereIsNoLine()
    {
        var (client, _) = Build(account: AccountWithPhone());

        Assert.False((await client.GetAsync(Student, null, " ", CancellationToken.None)).Show);
    }

    [Fact]
    public async Task WithThePhoneSwitchedOff_ThereIsNoLine_ForTeachersAndSpacesAlike()
    {
        var profile = StudentProfile.Provision(Student, "Анна");
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, DateTimeOffset.UnixEpoch, withSpaces: true);
        var (client, _) = Build(profile: profile, account: AccountWithPhone());

        Assert.False((await client.GetAsync(Student, "Дихання", "Марія", CancellationToken.None)).Show);
    }

    [Fact]
    public async Task ASpaceOnlyShare_StillDrawsTheLine_BecauseTheOneSwitchReadsOnWhileEitherFlagIsOn()
    {
        var profile = StudentProfile.Provision(Student, "Анна");
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, DateTimeOffset.UnixEpoch);
        var (client, _) = Build(profile: profile, account: AccountWithPhone());

        Assert.True((await client.GetAsync(Student, "Дихання", "Марія", CancellationToken.None)).Show);
    }

    [Fact]
    public async Task AnAccountWithAPhone_NamesBothAndAsksForNothing()
    {
        var (client, _) = Build(profile: StudentProfile.Provision(Student, "Анна"), account: AccountWithPhone());

        var line = await client.GetAsync(Student, "Дихання", "Марія", CancellationToken.None);

        Assert.Equal(new BookingContactLine(true, "Дихання", "Марія", AskPhone: false), line);
    }

    [Fact]
    public async Task AnAccountWithNoPhone_AsksForTheOptionalField_AndAPersonWithNoProfileYetHasTheDefault()
    {
        var (client, _) = Build(account: AccountWithoutPhone());

        var line = await client.GetAsync(Student, null, "Марія", CancellationToken.None);

        Assert.Equal(new BookingContactLine(true, null, "Марія", AskPhone: true), line);
    }

    [Fact]
    public async Task ATypedNumber_IsSavedAsTheContactPhone_NeverTheKeyAndNeverConfirmed()
    {
        var account = AccountWithoutPhone();
        var keyBefore = account.UserName;
        var (client, users) = Build(account: account);

        var saved = await client.SavePhoneAsync(Student, Typed, CancellationToken.None);

        Assert.Equal(BookingPhoneSave.Saved, saved);
        Assert.Equal(Typed, account.PhoneNumber);
        Assert.False(account.PhoneNumberConfirmed);
        Assert.Equal(keyBefore, account.UserName);
        await users.Received(1).UpdateAsync(account);
        await users.DidNotReceive().SetUserNameAsync(Arg.Any<FlowOSUser>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ANumberThatIsAnotherAccountsKey_IsRefused_AndThatAccountIsNotTouched()
    {
        var other = AccountWithPhone(Typed);
        var mine = AccountWithoutPhone();
        var (client, users) = Build(account: mine, holderOfTheNumber: other);

        var saved = await client.SavePhoneAsync(Student, Typed, CancellationToken.None);

        Assert.Equal(BookingPhoneSave.Taken, saved);
        Assert.Null(mine.PhoneNumber);
        await users.DidNotReceive().UpdateAsync(Arg.Any<FlowOSUser>());
    }

    [Fact]
    public async Task SomethingThatIsNotANumber_IsInvalid_AndNothingIsWritten()
    {
        var (client, users) = Build(account: AccountWithoutPhone());

        Assert.Equal(BookingPhoneSave.Invalid, await client.SavePhoneAsync(Student, "не номер", CancellationToken.None));
        await users.DidNotReceive().UpdateAsync(Arg.Any<FlowOSUser>());
    }

    [Fact]
    public async Task AnAccountThatAlreadyHasAPhone_IsNeverOverwritten()
    {
        var account = AccountWithPhone("+380671234567");
        var (client, users) = Build(account: account);

        await client.SavePhoneAsync(Student, Typed, CancellationToken.None);

        Assert.Equal("+380671234567", account.PhoneNumber);
        await users.DidNotReceive().UpdateAsync(Arg.Any<FlowOSUser>());
    }
}
