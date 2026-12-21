// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// FlowOS#11012, #11046, #11183 — the stand state «host-gates-and-acquirers»: the three things a staging pass of those issues could not reach because no state carried them.
//
// Two spaces, because a closed booking gate is a property of the whole space and a pass that must book and pay cannot run inside it.
//   • GateTenantSlug — booking opens in GateOpensInDays days (SetTenantBookingGate), two priced classes: a student's sheet of such a class shows no booking key and says when booking opens (#11012).
//   • AcquirersTenantSlug — open for booking, priced classes, TWO online acquirers connected (LiqPay and monobank, both declared placeholders — nothing here can charge, and the payer's choice
//     and the acquirer that reaches the checkout are what the pass reads, #11046), and a connected Telegram bot written as the connect handler writes it, without the call to Telegram
//     (a real token is the one thing a seed must never hold), so the bot sheet draws its two-key dock (#11183).
// One student account is a client of both spaces. Days are offsets from the seed clock (TIME-003), never literals. Idempotent: skips a space whose studio exists.
internal sealed class DemoHostGatesAndAcquirersScenario : ISeedScenario
{
    internal const string GateTenantSlug = "demo-gate-closed";
    internal const string AcquirersTenantSlug = "demo-two-acquirers";
    public const string GateHostEmail = "gates.host@demo.flowos.ua";
    public const string AcquirersHostEmail = "acquirers.host@demo.flowos.ua";
    public const string StudentEmail = "gates.student@demo.flowos.ua";
    public const string DemoPassword = "Demo!Gates#2026";

    internal const int GateOpensInDays = 21;
    private const long PriceKopecks = 35_000;
    private const int Capacity = 10;
    private const int StartHourLocal = 18;
    private static readonly int[] DayOffsets = [2, 4];
    private const string Discipline = "Hatha";
    private const string MonobankPlaceholderCredential = "flowos_placeholder_gates_mono";
    private const string BotPlaceholderToken = "0:flowos_placeholder_gates_bot";

    public string Name => "demo-host-gates-and-acquirers";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var student = await userManager.FindByEmailAsync(StudentEmail).ConfigureAwait(false);
        if (student is null)
        {
            student = FlowOSUser.CreatePlatformUser(SeedPhones.For(StudentEmail), StudentEmail);
            student.EmailConfirmed = true;
            ThrowIfFailed(await userManager.CreateAsync(student, DemoPassword).ConfigureAwait(false), "gates student");
        }

        var tenants = services.GetRequiredService<ITenantRepository>();

        if (await tenants.FindBySlugAsync(GateTenantSlug, cancellationToken).ConfigureAwait(false) is null)
        {
            var (tenantId, _) = await ProvisionSpaceAsync(
                services, GateTenantSlug, "Demo — запис ще не відкрито", GateHostEmail, student, cancellationToken).ConfigureAwait(false);
            await services.GetRequiredService<SetTenantBookingGateHandler>()
                .HandleAsync(new SetTenantBookingGateCommand(tenantId, SeedClock.Now(services).AddDays(GateOpensInDays)), cancellationToken)
                .ConfigureAwait(false);
        }

        if (await tenants.FindBySlugAsync(AcquirersTenantSlug, cancellationToken).ConfigureAwait(false) is null)
        {
            var (tenantId, hostId) = await ProvisionSpaceAsync(
                services, AcquirersTenantSlug, "Demo — два еквайри і бот", AcquirersHostEmail, student, cancellationToken).ConfigureAwait(false);
            await ConnectAcquirersAsync(services, tenantId, hostId, cancellationToken).ConfigureAwait(false);
            await ConnectBotAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        }

        // #11392 — the teacher's public page is what the «›» of the class sheet leads to; see DemoTeacherProfile. After the create-once halves above, so a space that already exists gets it at its next run.
        foreach (var hostEmail in new[] { GateHostEmail, AcquirersHostEmail })
        {
            if (await userManager.FindByEmailAsync(hostEmail).ConfigureAwait(false) is { } host)
                await DemoTeacherProfile.EnsureActiveAsync(services, new PlatformActorId(host.Id), Discipline, "Yoga", cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<(TenantId TenantId, Guid HostUserId)> ProvisionSpaceAsync(
        IServiceProvider services, string slug, string name, string hostEmail, FlowOSUser student, CancellationToken cancellationToken)
    {
        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(services, tenantId, name, slug, cancellationToken, [Discipline]).ConfigureAwait(false);

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = FlowOSUser.CreateTenantUser(SeedPhones.For(hostEmail), tenantId, hostEmail);
        host.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(host, DemoPassword).ConfigureAwait(false), "gates host");
        foreach (var role in new[] { FlowOSRoles.Host, FlowOSRoles.Teacher })
        {
            if (!await roleManager.RoleExistsAsync(role).ConfigureAwait(false))
                await roleManager.CreateAsync(new FlowOSRole(role)).ConfigureAwait(false);
            await userManager.AddToRoleAsync(host, role).ConfigureAwait(false);
        }

        await services.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, new PlatformActorId(student.Id), StudentEmail), cancellationToken)
            .ConfigureAwait(false);

        var hostActorId = new PlatformActorId(host.Id);
        const string instructorName = "Демо Викладач";
        var profile = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(hostActorId, instructorName), cancellationToken).ConfigureAwait(false);
        // The classes below take their discipline from this list (#13243); DemoTeacherProfile adds it only after them.
        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(profile.Id), Discipline, "Yoga"), cancellationToken).ConfigureAwait(false);
        var instructor = await services.GetRequiredService<CreateStudioInstructorHandler>()
            .HandleAsync(new CreateStudioInstructorCommand(tenantId, instructorName), cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<LinkInstructorActorHandler>()
            .HandleAsync(new LinkInstructorActorCommand(tenantId, new StudioInstructorId(instructor.Id), hostActorId), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<SetPaymentTimingPolicyHandler>()
            .HandleAsync(new SetPaymentTimingPolicyCommand(tenantId, PaymentTimingPolicy.Optional), cancellationToken).ConfigureAwait(false);

        var studioTime = services.GetRequiredService<StudioTime>();
        var create = services.GetRequiredService<CreateScheduleSlotHandler>();
        var openBooking = services.GetRequiredService<OpenSlotForBookingHandler>();
        foreach (var offset in DayOffsets)
        {
            var startUtc = studioTime.StartOfDay(studioTime.Today.AddDays(offset)).AddHours(StartHourLocal);
            var slot = await create
                .HandleAsync(
                    new CreateScheduleSlotCommand(
                        tenantId, "Хатха-йога · демо", startUtc, startUtc.AddHours(1), Capacity, Discipline,
                        InstructorId: new StudioInstructorId(instructor.Id), PriceKopecks: PriceKopecks),
                    cancellationToken)
                .ConfigureAwait(false);
            await openBooking
                .HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slot.Id)), cancellationToken)
                .ConfigureAwait(false);
        }

        return (tenantId, host.Id);
    }

    private static async Task ConnectAcquirersAsync(IServiceProvider services, TenantId tenantId, Guid hostUserId, CancellationToken cancellationToken)
    {
        var connect = services.GetRequiredService<ConnectPaymentProviderHandler>();
        var payout = new PayoutDestination("IBAN •• 0000 · Демо-стенд", "ФОП Демо-стенд");

        await connect.HandleAsync(
            new ConnectPaymentProviderCommand(
                ConnectionOwner.Studio(tenantId), PaymentProvider.LiqPay, LiqPayCredential.Placeholder("gates").Encode(), payout, hostUserId),
            cancellationToken).ConfigureAwait(false);
        await connect.HandleAsync(
            new ConnectPaymentProviderCommand(
                ConnectionOwner.Studio(tenantId), PaymentProvider.Monobank, MonobankPlaceholderCredential, payout, hostUserId),
            cancellationToken).ConfigureAwait(false);
    }

    private static async Task ConnectBotAsync(IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var configs = services.GetRequiredService<ITelegramBotConfigRepository>();
        var now = SeedClock.Now(services);
        var config = TelegramBotConfig.Create(
            tenantId, Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"), BotPlaceholderToken, "uk", [], now);
        await configs.AddAsync(config, cancellationToken).ConfigureAwait(false);
        await configs.SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
