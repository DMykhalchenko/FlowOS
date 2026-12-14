// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// FlowOS#11048, layer 4 (D4a) — the stand state «host-evening-with-a-full-room»: a studio on the evening of a class booked to capacity, with a waitlist behind it. One class tomorrow at 18:30 with three
// seats, three clients booked into them and two more waiting, so the host's roster reads «full», the queue reads first and second place, and nobody can book the class. The day is an offset from the seed
// clock (SeedClock, TIME-003): the class is «tomorrow evening» on the day the state is made, never a literal date, and it is always ahead of the clock because a booking refuses a class that has started.
//
// The people are CRM clients of the studio, not accounts: what the host's evening needs is the roster and the queue, and a client list is what both read. Idempotent: skips when its studio exists.
internal sealed class DemoHostFullRoomScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-full-room";
    public const string HostEmail = "fullroom.host@demo.flowos.ua";
    public const string DemoPassword = "Demo!FullRoom#2026";

    internal const string ClassTitle = "Вечірня практика: усі місця зайняті";
    internal const int Capacity = 3;
    internal const int Waiting = 2;

    public string Name => "demo-host-full-room";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo — Вечір з повною залою", TenantSlug, cancellationToken).ConfigureAwait(false);

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = FlowOSUser.CreateTenantUser(SeedPhones.For(HostEmail), tenantId, HostEmail);
        host.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(host, DemoPassword).ConfigureAwait(false), "full-room host");
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);

        var now = SeedClock.Now(services);
        var start = new DateTimeOffset(now.UtcDateTime.Date.AddDays(1).AddHours(18).AddMinutes(30), TimeSpan.Zero);
        var slot = await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(tenantId, ClassTitle, start, start.AddMinutes(60), Capacity, "Pilates"), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<OpenSlotForBookingHandler>()
            .HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slot.Id)), cancellationToken)
            .ConfigureAwait(false);

        var createClient = services.GetRequiredService<CreateClientHandler>();
        async Task<ClientId> ClientAsync(string firstName)
        {
            var client = await createClient
                .HandleAsync(new CreateClientCommand(tenantId, firstName, "Зала", Email: null, Phone: null, GdprConsentGiven: true), cancellationToken)
                .ConfigureAwait(false);
            return new ClientId(client.Id);
        }

        var book = services.GetRequiredService<CreateBookingHandler>();
        for (var i = 1; i <= Capacity; i++)
            await book.HandleAsync(
                new CreateBookingCommand(
                    tenantId, await ClientAsync($"Місце{i}").ConfigureAwait(false), new SlotId(slot.Id), Capacity,
                    TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: start,
                    SlotStatusIsBookingOpen: true, MembershipId: null)
                { Author = BookingAuthor.Person },
                cancellationToken).ConfigureAwait(false);

        var join = services.GetRequiredService<JoinWaitlistHandler>();
        for (var i = 1; i <= Waiting; i++)
            await join.HandleAsync(
                new JoinWaitlistCommand(
                    tenantId, await ClientAsync($"Черга{i}").ConfigureAwait(false), new SlotId(slot.Id), Capacity, start,
                    SlotStatusIsBookingOpen: true, BookerIsSlotInstructor: false),
                cancellationToken).ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
