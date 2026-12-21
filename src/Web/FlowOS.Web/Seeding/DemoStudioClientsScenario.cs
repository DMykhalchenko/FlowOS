// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Studios;
using ClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #6764 — a studio's client list in the shapes the host feed has to tell apart: a client with an unlimited
// membership (#6736), one with a counted membership, one the studio set inactive, and one it set inactive
// and then took back (#6621). The inactive pair is what «hide inactive clients» (#6596) filters.
// Idempotent: skips entirely if the demo-crm tenant already exists.
internal sealed class DemoStudioClientsScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-crm";
    public const string HostEmail = "crm.host@demo.flowos.ua";
    public const string UnlimitedClientEmail = "crm.unlimited@demo.flowos.ua";
    public const string CountedClientEmail = "crm.counted@demo.flowos.ua";
    public const string InactiveClientEmail = "crm.inactive@demo.flowos.ua";
    public const string ReturnedClientEmail = "crm.returned@demo.flowos.ua";

    private static readonly IReadOnlyList<DemoPeople.ClassSpec> Classes =
    [
        new(1, 11, "Mat Pilates", "Pilates", 12, "cover-5.jpg"),
        new(4, 18, "Хатха-йога", "Hatha", 14, "cover-6.jpg"),
        new(8, 11, "Mat Pilates", "Pilates", 12, "cover-5.jpg"),
        new(10, 18, "Хатха-йога", "Hatha", 14, "cover-6.jpg"),
    ];

    public string Name => "demo-studio-clients";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenants = services.GetRequiredService<ITenantRepository>();
        if (await tenants.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            var existingId = new TenantId(existing.Id.Value);
            await DemoPeople.EnsureStudioAddressAsync(services, TenantSlug, DemoPeople.Odesa, cancellationToken).ConfigureAwait(false);
            var existingInstructor = await DemoPeople.EnsureHostOnRosterAsync(services, existingId, HostEmail, SeedImages.TeacherAvatars[0], cancellationToken)
                .ConfigureAwait(false);
            await DemoPeople.TopUpStudioClassesAsync(services, existingId, existingInstructor, Classes, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Clients Studio — Одеса", TenantSlug, cancellationToken, ["Hatha", "Pilates"])
            .ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(20261006) };
        await DemoPeople.CreatePractitionerAsync(
            services, HostEmail, faker.Name.FullName(), Classes.Select(c => c.Discipline).Distinct().ToList(), tenantId, avatarFile: null, galleryFiles: [], cancellationToken)
            .ConfigureAwait(false);

        await DemoPeople.EnsureStudioAddressAsync(services, TenantSlug, DemoPeople.Odesa, cancellationToken).ConfigureAwait(false);
        var instructor = await DemoPeople.EnsureHostOnRosterAsync(services, tenantId, HostEmail, SeedImages.TeacherAvatars[0], cancellationToken)
            .ConfigureAwait(false);
        await DemoPeople.TopUpStudioClassesAsync(services, tenantId, instructor, Classes, cancellationToken).ConfigureAwait(false);

        var now = SeedClock.Now(services);
        var createMembership = services.GetRequiredService<CreateMembershipHandler>();

        var unlimitedActor = await DemoPeople.CreateStudentAsync(
            services, UnlimitedClientEmail, faker.Name.FullName(), avatarFile: null, cancellationToken).ConfigureAwait(false);
        var unlimitedClient = await services.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, unlimitedActor, UnlimitedClientEmail), cancellationToken)
            .ConfigureAwait(false);
        await createMembership.HandleAsync(new CreateMembershipCommand(
                tenantId, new MembershipClientId(unlimitedClient.Value), "Безліміт на місяць", Visits: 0,
                now.AddDays(-5), now.AddDays(25), IsUnlimited: true), cancellationToken)
            .ConfigureAwait(false);

        var createClient = services.GetRequiredService<CreateClientHandler>();
        var counted = await createClient
            .HandleAsync(new CreateClientCommand(tenantId, faker.Name.FirstName(), faker.Name.LastName(), CountedClientEmail, Phone: null, GdprConsentGiven: true), cancellationToken)
            .ConfigureAwait(false);
        await createMembership.HandleAsync(new CreateMembershipCommand(
                tenantId, new MembershipClientId(counted.Id), "Абонемент на 8 занять", Visits: 8,
                now.AddDays(-10), now.AddDays(50)), cancellationToken)
            .ConfigureAwait(false);

        var inactivate = services.GetRequiredService<InactivateClientHandler>();

        var inactive = await createClient
            .HandleAsync(new CreateClientCommand(tenantId, faker.Name.FirstName(), faker.Name.LastName(), InactiveClientEmail, Phone: null, GdprConsentGiven: true), cancellationToken)
            .ConfigureAwait(false);
        await inactivate.HandleAsync(new InactivateClientCommand(tenantId, new ClientId(inactive.Id)), cancellationToken)
            .ConfigureAwait(false);

        var returned = await createClient
            .HandleAsync(new CreateClientCommand(tenantId, faker.Name.FirstName(), faker.Name.LastName(), ReturnedClientEmail, Phone: null, GdprConsentGiven: true), cancellationToken)
            .ConfigureAwait(false);
        var returnedId = new ClientId(returned.Id);
        await inactivate.HandleAsync(new InactivateClientCommand(tenantId, returnedId), cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<ReactivateClientHandler>()
            .HandleAsync(new ReactivateClientCommand(tenantId, returnedId), cancellationToken).ConfigureAwait(false);
    }
}
