// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// Pentest A (#9891, OWASP A01) — a Host of studio B neither sees nor removes the classes of studio A. The list is output-cached
/// ("tenant-schedule"), so the A-then-B order matters: a cache keyed without the tenant would hand B the list A just filled.
/// </summary>
/// <remarks>
/// Container-backed (real Postgres): a slot's create path filters on <c>TimeRange</c> members, which the InMemory provider cannot
/// translate (see <see cref="ScheduleCreateEndpointTests"/>). Each studio gets a hall so the create path has somewhere to put a class.
/// </remarks>
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class ScheduleCrossTenantEndpointTests : IAsyncLifetime
{
    private static readonly Guid UserA = Guid.Parse("98910000-0000-4000-8000-0000000000a3");
    private static readonly Guid UserB = Guid.Parse("98910000-0000-4000-8000-0000000000b3");
    private static readonly Guid TenantA = Guid.Parse("98910000-0000-4000-8000-0000000000ac");
    private static readonly Guid TenantB = Guid.Parse("98910000-0000-4000-8000-0000000000bd");

    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_schedule_xtenant_test_" + Guid.NewGuid().ToString("N");

    private TwoStudiosScheduleWebFactory _factory = default!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        var connectionString = _postgres.GetConnectionString(_databaseName);

        var options = new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(connectionString).Options;
        await using (var ctx = new SchedulingDbContext(options))
        {
            await ctx.Database.MigrateAsync();
        }

        await OutboxSchema.EnsureCreatedAsync(connectionString);

        _factory = new TwoStudiosScheduleWebFactory(connectionString);
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        db.Halls.Add(Hall.Create(new TenantId(TenantA), "Hall of studio A", 100));
        db.Halls.Add(Hall.Create(new TenantId(TenantB), "Hall of studio B", 100));
        await db.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task AHostOfAnotherTenant_ListingTheSchedule_DoesNotSeeTheClassOfTheFirst_EvenAfterTheFirstFilledTheCache()
    {
        using var a = HostOf(UserA, TenantA);
        var id = await CreateSlotAsync(a);
        Assert.Contains(id.ToString(), await a.GetStringAsync("/schedule?page=1&pageSize=20"), StringComparison.OrdinalIgnoreCase);

        using var b = HostOf(UserB, TenantB);
        var listed = await b.GetStringAsync("/schedule?page=1&pageSize=20");

        Assert.DoesNotContain(id.ToString(), listed, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AHostOfAnotherTenant_DeletingTheClass_IsRefused_AndItStaysOnTheSchedule()
    {
        using var a = HostOf(UserA, TenantA);
        var id = await CreateSlotAsync(a);

        using var b = HostOf(UserB, TenantB);
        var response = await b.DeleteAsync($"/schedule/{id}");

        Assert.False(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent, $"a foreign tenant deleted the class ({(int)response.StatusCode})");
        Assert.Contains(id.ToString(), await a.GetStringAsync("/schedule?page=1&pageSize=20"), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<Guid> CreateSlotAsync(HttpClient host)
    {
        var start = new DateTimeOffset(2030, 6, 3, 10, 0, 0, TimeSpan.Zero);
        var response = await host.PostAsJsonAsync("/schedule", new { Title = "Morning Flow", StartUtc = start, EndUtc = start.AddHours(1), Capacity = 10, Discipline = "Hatha" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private HttpClient HostOf(Guid user, Guid tenant)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(MembershipsAuthHandler.UserIdHeader, user.ToString());
        client.DefaultRequestHeaders.Add(MembershipsAuthHandler.RoleHeader, FlowOSRoles.Host);
        client.DefaultRequestHeaders.Add(MembershipsAuthHandler.TenantHeader, tenant.ToString());
        return client;
    }
}

// ScheduleCreateWebFactory with the header-driven principal of MembershipsAuthHandler instead of one fixed studio.
internal sealed class TwoStudiosScheduleWebFactory(string schedulingConnectionString) : ScheduleCreateWebFactory(schedulingConnectionString)
{
    protected override void ConfigureAuthentication(IServiceCollection services)
    {
        services.AddAuthentication(MembershipsAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, MembershipsAuthHandler>(MembershipsAuthHandler.SchemeName, _ => { });
        services.PostConfigure<AuthenticationOptions>(options =>
        {
            options.DefaultAuthenticateScheme = MembershipsAuthHandler.SchemeName;
            options.DefaultChallengeScheme = MembershipsAuthHandler.SchemeName;
            options.DefaultScheme = MembershipsAuthHandler.SchemeName;
        });
    }
}
