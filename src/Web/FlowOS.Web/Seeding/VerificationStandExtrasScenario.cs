// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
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
//  * a studio-less teacher with a PRICED class (vstand.solo): the guest page /events/{SlotId}/book shows
//    «350 ₴ · оплата на місці» only for a slot that has a price (VenuelessBookingPage, owner 28.10), and the
//    only seeded venueless class has none.
//
// Same marker as the rest of the stand (the e-mail domain), so verification-stand-cleanup removes them.
// Create-once per account; the priced class is topped up when none falls in the next 30 days, the way
// demo-solo-teacher keeps its own, so the stand does not age out.
internal sealed class VerificationStandExtrasScenario : ISeedScenario
{
    public const string EmptyTeacherEmail = "vstand.empty@" + VerificationStandScenario.EmailDomain;
    public const string SoloTeacherEmail = "vstand.solo@" + VerificationStandScenario.EmailDomain;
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

        var solo = await users.FindByEmailAsync(SoloTeacherEmail).ConfigureAwait(false);
        var soloActor = solo is null
            ? (await DemoPeople.CreatePractitionerAsync(
                services, SoloTeacherEmail, faker.Name.FullName(), ["Yin"], hostTenantId: null,
                avatarFile: null, galleryFiles: [], cancellationToken).ConfigureAwait(false)).ActorId
            : new PlatformActorId(solo.Id);

        await EnsureUpcomingPricedClassAsync(services, soloActor, cancellationToken).ConfigureAwait(false);
    }

    private static async Task EnsureUpcomingPricedClassAsync(
        IServiceProvider services, PlatformActorId teacher, CancellationToken cancellationToken)
    {
        var now = (services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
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
