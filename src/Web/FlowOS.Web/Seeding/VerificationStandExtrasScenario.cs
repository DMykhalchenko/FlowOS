// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #10061 — two states the staging verification run of #10039 could not reach, both found by trying:
//
//  * a teacher with NO collaborations (vstand.empty): every other seeded teacher holds at least one row, so
//    the empty state of /practitioner/collaborations (boards CollaborationsEmpty / DeskCollaborationsEmpty)
//    could not be measured;
//  * a person whose ONLY way in is a Google login (vstand.lastway, #11879): no phone, no password, so the
//    guard «the last way cannot be removed» (SignInWays.EnsureCanRemove) is reachable from «Способи входу»
//    by a real click — every other seeded account holds a confirmed phone, which that screen never removes;
//  * a studio-less teacher with a PRICED class (vstand.solo): the guest page /events/{SlotId}/book shows
//    «350 ₴ · оплата на місці» only for a slot that has a price (VenuelessBookingPage, owner 28.10), and the
//    only seeded venueless class has none.
//
// Same marker as the rest of the stand (the e-mail domain), so a reset of the state stand-verification archives them.
// Create-once per account; the priced class is topped up when none falls in the next 30 days, the way
// demo-solo-teacher keeps its own, so the stand does not age out.
internal sealed class VerificationStandExtrasScenario : ISeedScenario
{
    public const string EmptyTeacherEmail = "vstand.empty@" + VerificationStandScenario.EmailDomain;
    public const string SoloTeacherEmail = "vstand.solo@" + VerificationStandScenario.EmailDomain;
    public const string LastWayEmail = "vstand.lastway@" + VerificationStandScenario.EmailDomain;
    public const string TwoWaysEmail = "vstand.twoways@" + VerificationStandScenario.EmailDomain;
    internal const string LastWayGoogleKey = "stand-google-subject-lastway";
    internal const string TwoWaysGoogleKey = "stand-google-subject-twoways";
    internal const string TwoWaysFacebookKey = "stand-facebook-subject-twoways";
    public const long ClassPriceKopecks = 35_000;

    public string Name => "verification-stand-extras";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var users = services.GetRequiredService<UserManager<FlowOSUser>>();
        var faker = new Faker("uk") { Random = new Randomizer(20261111) };

        if (await users.FindByEmailAsync(EmptyTeacherEmail).ConfigureAwait(false) is null)
        {
            await DemoPeople.CreatePractitionerAsync(
                services, EmptyTeacherEmail, faker.Name.FullName(), ["Hatha"], hostTenantId: null,
                avatarFile: null, galleryFiles: [], cancellationToken).ConfigureAwait(false);
        }

        if (await users.FindByEmailAsync(LastWayEmail).ConfigureAwait(false) is null)
            await CreateGoogleOnlyStudentAsync(services, users, faker.Name.FullName(), cancellationToken).ConfigureAwait(false);

        if (await users.FindByEmailAsync(TwoWaysEmail).ConfigureAwait(false) is null)
            await CreateGoogleAndFacebookStudentAsync(services, users, faker.Name.FullName(), cancellationToken).ConfigureAwait(false);

        var solo = await users.FindByEmailAsync(SoloTeacherEmail).ConfigureAwait(false);
        var soloActor = solo is null
            ? (await DemoPeople.CreatePractitionerAsync(
                services, SoloTeacherEmail, faker.Name.FullName(), ["Yin"], hostTenantId: null,
                avatarFile: null, galleryFiles: [], cancellationToken).ConfigureAwait(false)).ActorId
            : new PlatformActorId(solo.Id);

        await EnsureUpcomingPricedClassAsync(services, soloActor, cancellationToken).ConfigureAwait(false);
    }

    // Made like every platform account, with no password, then given a Google login and released from its number the way the profile's «Це не я» does (DEC-365): Google is the one door.
    private static async Task CreateGoogleOnlyStudentAsync(
        IServiceProvider services, UserManager<FlowOSUser> users, string displayName, CancellationToken cancellationToken)
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(LastWayEmail), LastWayEmail);
        user.EmailConfirmed = true;
        ThrowIfFailed(await users.CreateAsync(user).ConfigureAwait(false), "the account");
        ThrowIfFailed(
            await users.AddLoginAsync(user, new UserLoginInfo(Account.SocialAuthSchemes.Google, LastWayGoogleKey, Account.SocialAuthSchemes.Google)).ConfigureAwait(false),
            "the Google login");
        user.ReleaseClaimedPhone(SeedPhones.For(LastWayEmail));
        ThrowIfFailed(await users.UpdateAsync(user).ConfigureAwait(false), "the account without a phone");

        await services.GetRequiredService<ProvisionStudentProfileHandler>()
            .HandleAsync(new ProvisionStudentProfileCommand(new PlatformActorId(user.Id), displayName), cancellationToken)
            .ConfigureAwait(false);
    }

    // The same shape with a second door (#11879): Facebook can be removed and read back, then Google is the last way and is refused.
    private static async Task CreateGoogleAndFacebookStudentAsync(
        IServiceProvider services, UserManager<FlowOSUser> users, string displayName, CancellationToken cancellationToken)
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(TwoWaysEmail), TwoWaysEmail);
        user.EmailConfirmed = true;
        ThrowIfFailed(await users.CreateAsync(user).ConfigureAwait(false), "the account");
        ThrowIfFailed(
            await users.AddLoginAsync(user, new UserLoginInfo(Account.SocialAuthSchemes.Google, TwoWaysGoogleKey, Account.SocialAuthSchemes.Google)).ConfigureAwait(false),
            "the Google login");
        ThrowIfFailed(
            await users.AddLoginAsync(user, new UserLoginInfo(Account.SocialAuthSchemes.Facebook, TwoWaysFacebookKey, Account.SocialAuthSchemes.Facebook)).ConfigureAwait(false),
            "the Facebook login");
        user.ReleaseClaimedPhone(SeedPhones.For(TwoWaysEmail));
        ThrowIfFailed(await users.UpdateAsync(user).ConfigureAwait(false), "the account without a phone");

        await services.GetRequiredService<ProvisionStudentProfileHandler>()
            .HandleAsync(new ProvisionStudentProfileCommand(new PlatformActorId(user.Id), displayName), cancellationToken)
            .ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException($"Verification stand seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }

    private static async Task EnsureUpcomingPricedClassAsync(
        IServiceProvider services, PlatformActorId teacher, CancellationToken cancellationToken)
    {
        var now = SeedClock.Now(services);
        var upcoming = await services.GetRequiredService<IScheduleSlotRepository>()
            .GetOwnedOrLedInWindowAsync(teacher, [], now, now.AddDays(30), cancellationToken).ConfigureAwait(false);
        if (upcoming.Count > 0)
            return;

        var start = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero).AddDays(3).AddHours(17);
        await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(
                TenantId: null, "Йога в парку · перевірка запису", start, start.AddHours(1).AddMinutes(15), 10, "Yin",
                PriceKopecks: ClassPriceKopecks, CreatedByActorId: teacher, Location: "Київ, парк «Шевченка»"), cancellationToken)
            .ConfigureAwait(false);
    }
}
