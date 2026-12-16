// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.Leasing;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #8552 layer 2/3 — «Створити» of «Новий простір»: a registered person with no studio gets one, with everything the five steps held. The terms of the first hall are a Leasing
// write, so each test answers the call through a double and reads what it was asked.
public sealed class PremisesSpaceCreatorTests(ActivateHostWebFactory factory) : IClassFixture<ActivateHostWebFactory>
{
    private readonly ActivateHostWebFactory _factory = factory.ResetPlatformStore().ResetStore<ActivateHostWebFactory, SchedulingDbContext>();

    private static RentalTermsForm Terms(long hourPrice = 30000) =>
        new(null, hourPrice, hourPrice, new TimeOnly(18, 0), 22 * 60, false, "Manual", 24, [], [], true);

    [Fact]
    public async Task Create_LaysTheStudioTheFirstHallAndTheirTerms_ForAPersonWithoutOne()
    {
        var terms = Substitute.For<IRentalTermsClient>();
        _factory.TermsClient = terms;
        try
        {
            var userId = await SeedStudentAsync("space-owner");

            var result = await CreateAsync(userId, Request("Простір Дихання", "prostir-dykhannia"));

            Assert.Equal(PremisesSpaceOutcome.Created, result.Outcome);
            Assert.NotNull(result.FirstHallId);
            using var scope = _factory.Services.CreateScope();
            var tenant = await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Tenants
                .Select(t => new { t.Slug, t.PremisesKind, t.OperatingMode, t.AddressLocality }).SingleAsync();
            Assert.Equal("prostir-dykhannia", tenant.Slug);
            Assert.Equal(PremisesKind.Hall, tenant.PremisesKind);
            Assert.Equal(OperatingMode.Both, tenant.OperatingMode);
            Assert.Equal("Київ", tenant.AddressLocality);

            var hall = await scope.ServiceProvider.GetRequiredService<SchedulingDbContext>().Halls.Select(h => new { h.Id, h.Name }).SingleAsync();
            Assert.Equal(result.FirstHallId, hall.Id.Value);
            Assert.Equal("Простір Дихання", hall.Name);

            await terms.Received(1).SaveAsync(
                Arg.Any<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>(),
                Arg.Is<RentalTermsForm>(f => f.HallId == result.FirstHallId && f.HourPriceKopecks == 30000),
                Arg.Any<CancellationToken>());
        }
        finally
        {
            _factory.TermsClient = null;
        }
    }

    [Fact]
    public async Task Create_WithATakenAddress_RefusesAndWritesNothing()
    {
        _factory.TakenSlug = "taken";
        try
        {
            var userId = await SeedStudentAsync("taken-owner");

            var result = await CreateAsync(userId, Request("Другий", "taken"));

            Assert.Equal(PremisesSpaceOutcome.Refused, result.Outcome);
            Assert.Equal("tenant.slug_taken", result.Code);
            using var scope = _factory.Services.CreateScope();
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Tenants.CountAsync());
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<SchedulingDbContext>().Halls.CountAsync());
        }
        finally
        {
            _factory.TakenSlug = null;
        }
    }

    [Fact]
    public async Task Create_WhenTheTermsCannotBeSaved_LeavesTheSpace_AndSaysTheTermsAreMissing()
    {
        var terms = Substitute.For<IRentalTermsClient>();
        terms.SaveAsync(default, default!, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("platform.quota_exceeded.rentable_halls"));
        _factory.TermsClient = terms;
        try
        {
            var userId = await SeedStudentAsync("no-rent-owner");

            var result = await CreateAsync(userId, Request("Без оренди", "bez-orendy"));

            Assert.Equal(PremisesSpaceOutcome.CreatedPartially, result.Outcome);
            Assert.True(result.TermsNotSaved);
            Assert.Equal("platform.quota_exceeded.rentable_halls", result.Code);
            using var scope = _factory.Services.CreateScope();
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Tenants.CountAsync());
        }
        finally
        {
            _factory.TermsClient = null;
        }
    }

    [Fact]
    public async Task Create_ForAPersonWhoAlreadyHasAStudio_RefusesAndChangesNothing()
    {
        var terms = Substitute.For<IRentalTermsClient>();
        _factory.TermsClient = terms;
        try
        {
            var userId = await SeedStudentAsync("twice-owner");
            await CreateAsync(userId, Request("Один", "odyn"));

            var again = await CreateAsync(userId, Request("Два", "dva"));

            Assert.Equal(PremisesSpaceOutcome.Refused, again.Outcome);
            Assert.Equal("tenant.already_exists", again.Code);
            using var scope = _factory.Services.CreateScope();
            Assert.Equal("odyn", await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Tenants.Select(t => t.Slug).SingleAsync());
        }
        finally
        {
            _factory.TermsClient = null;
        }
    }

    private static PremisesSpaceRequest Request(string name, string slug) => new(
        name, slug, "Київ", PremisesKind.Hall, OperatingMode.Both,
        [new PlaceAmenityDto("power.generator", 8, null, null, null, null, null, null)],
        [],
        [],
        Terms());

    private async Task<PremisesSpaceResult> CreateAsync(Guid userId, PremisesSpaceRequest request)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IPremisesSpaceCreator>().CreateAsync(userId, request, CancellationToken.None);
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
