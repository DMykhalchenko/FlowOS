// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Web.Seeding;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #8552 — the one door a person without a studio becomes its host through, shared by
// `/account/complete-host-onboarding` and the premises wizard's «Створити». The wizard's person is an account
// that already exists (registered as a student), so every test starts from a user with no tenant.
public sealed class HostProvisioningTests(ActivateHostWebFactory factory) : IClassFixture<ActivateHostWebFactory>
{
    private readonly ActivateHostWebFactory _factory = factory.ResetPlatformStore();

    [Fact]
    public async Task Provision_ForARegisteredPersonWithoutATenant_LaysTheTenantTheRoleAndTheProfile()
    {
        var userId = await SeedStudentAsync("fresh-host");

        var result = await ProvisionAsync(userId, new HostProvisioningRequest(
            "Простір Дихання", "olena", "fresh-host@flowos.local",
            Slug: "Prostir-Dykhannia",
            City: "Київ",
            Premises: new PremisesChoice(PremisesKind.Hall, OperatingMode.Both)));

        Assert.Equal(HostProvisioningOutcome.Provisioned, result.Outcome);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        // Projected: the in-memory provider cannot materialise a Tenant whole (its owned Coordinates).
        var tenant = await db.Tenants.Select(t => new { t.Id, t.Slug, t.PremisesKind, t.OperatingMode }).SingleAsync();
        Assert.Equal("prostir-dykhannia", tenant.Slug);
        Assert.Equal(PremisesKind.Hall, tenant.PremisesKind);
        Assert.Equal(OperatingMode.Both, tenant.OperatingMode);

        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByIdAsync(userId.ToString());
        Assert.Equal(tenant.Id, user!.TenantId);
        Assert.True(await users.IsInRoleAsync(user, FlowOSRoles.Host));
        Assert.Contains(await users.GetClaimsAsync(user), c => c.Type == "studio_name" && c.Value == "Простір Дихання");
    }

    [Fact]
    public async Task Provision_WithATakenSlug_RefusesBeforeTheFirstWrite()
    {
        _factory.TakenSlug = "taken";
        try
        {
            var userId = await SeedStudentAsync("second-host");

            var result = await ProvisionAsync(userId, new HostProvisioningRequest("Другий", "second", "second-host@flowos.local", Slug: "TAKEN"));

            Assert.Equal(HostProvisioningOutcome.SlugTaken, result.Outcome);
            using (var scope = _factory.Services.CreateScope())
                Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Tenants.CountAsync());
            await AssertNothingWrittenForAsync(userId);
        }
        finally
        {
            _factory.TakenSlug = null;
        }
    }

    [Fact]
    public async Task Provision_WithAnUndefinedPremisesKind_RefusesBeforeTheFirstWrite()
    {
        var userId = await SeedStudentAsync("bad-kind");

        var result = await ProvisionAsync(userId, new HostProvisioningRequest(
            "Простір", "olena", "bad-kind@flowos.local",
            Premises: new PremisesChoice((PremisesKind)99, OperatingMode.Rental)));

        Assert.Equal(HostProvisioningOutcome.Invalid, result.Outcome);
        await AssertNothingWrittenForAsync(userId);
    }

    [Fact]
    public async Task Provision_WithoutAName_RefusesBeforeTheFirstWrite()
    {
        var userId = await SeedStudentAsync("no-name");

        var result = await ProvisionAsync(userId, new HostProvisioningRequest("  ", "olena", "no-name@flowos.local"));

        Assert.Equal(HostProvisioningOutcome.Invalid, result.Outcome);
        await AssertNothingWrittenForAsync(userId);
    }

    [Fact]
    public async Task Provision_ForAPersonWhoAlreadyHasAStudio_ChangesNothing()
    {
        var userId = await SeedStudentAsync("twice");
        await ProvisionAsync(userId, new HostProvisioningRequest("Один", "twice", "twice@flowos.local", Slug: "one"));

        var result = await ProvisionAsync(userId, new HostProvisioningRequest("Два", "twice", "twice@flowos.local", Slug: "two"));

        Assert.Equal(HostProvisioningOutcome.AlreadyHasTenant, result.Outcome);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal("one", await db.Tenants.Select(t => t.Slug).SingleAsync());
    }

    private async Task<HostProvisioningResult> ProvisionAsync(Guid userId, HostProvisioningRequest request)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = (await users.FindByIdAsync(userId.ToString()))!;
        return await scope.ServiceProvider.GetRequiredService<HostProvisioning>()
            .ProvisionAsync(user, request, CancellationToken.None);
    }

    // Nothing written means: no tenant for that person, no Host role, no claim — the refusal came first.
    private async Task AssertNothingWrittenForAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = (await users.FindByIdAsync(userId.ToString()))!;
        Assert.Null(user.TenantId);
        Assert.False(await users.IsInRoleAsync(user, FlowOSRoles.Host));
        Assert.DoesNotContain(await users.GetClaimsAsync(user), c => c.Type == "studio_name");
    }

    private async Task<Guid> SeedStudentAsync(string name)
    {
        using var scope = _factory.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<FlowOSRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        if (!await roles.RoleExistsAsync(FlowOSRoles.Student))
            await roles.CreateAsync(new FlowOSRole(FlowOSRoles.Student));

        var email = name + "@flowos.local";
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = true;
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, FlowOSRoles.Student);
        return user.Id;
    }
}
