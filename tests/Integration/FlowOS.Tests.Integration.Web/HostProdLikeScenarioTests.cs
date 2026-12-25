// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// FlowOS#11048, layer 4 (D8) — the first prod-like state, on a real host and a real Postgres, and the check that is the reason it exists: the fix of #11044 on the record the bug left behind. The state holds a
// host who does not teach and three students; the test then does the action the fix is about — a booking of the account's student hands the account's confirmed phone to the linked record — and reads the three
// records: the one with no phone gets the account's, the one with no phone anywhere stays empty, the one the studio typed keeps the studio's number. One fact (the host boot is minutes).
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class HostProdLikeScenarioTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_prodlike_seed_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-prodlike-seed-media", Guid.NewGuid().ToString("N")));
        SetEnvironment("ConnectionStrings__Platform", _connectionString);
        SetEnvironment("ConnectionStrings__Integrations", _connectionString);

        _factory = new MockupsWebFactory(_connectionString);
        _ = _factory.Services;
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        foreach (var (name, value) in _savedEnvironment)
            Environment.SetEnvironmentVariable(name, value);
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task TheStateHoldsTheShapeOfProd_AndTheFixOf11044FillsTheRecordTheBugLeft()
    {
        await SeedAsync();

        // The owner does not teach: the Host role and no Teacher role, no practitioner profile.
        Assert.Equal(1, await CountAsync(
            "public.\"AspNetUsers\" u join public.\"AspNetUserRoles\" ur on ur.\"UserId\" = u.\"Id\" join public.\"AspNetRoles\" r on r.\"Id\" = ur.\"RoleId\" "
            + $"where lower(u.\"Email\") = '{DemoHostProdLikeScenario.HostEmail}' and r.\"Name\" = 'Host'"));
        Assert.Equal(0, await CountAsync(
            "public.\"AspNetUsers\" u join public.\"AspNetUserRoles\" ur on ur.\"UserId\" = u.\"Id\" join public.\"AspNetRoles\" r on r.\"Id\" = ur.\"RoleId\" "
            + $"where lower(u.\"Email\") = '{DemoHostProdLikeScenario.HostEmail}' and r.\"Name\" = 'Teacher'"));

        // The records as the bug left them: linked to an account, and only the studio-typed one holds a phone.
        Assert.Null(await PhoneOfAsync(DemoHostProdLikeScenario.AccountPhoneStudentEmail));
        Assert.Null(await PhoneOfAsync(DemoHostProdLikeScenario.NoPhoneStudentEmail));
        Assert.Equal(DemoHostProdLikeScenario.StudioTypedPhone, await PhoneOfAsync(DemoHostProdLikeScenario.StudioPhoneStudentEmail));

        // The action: each of the three books again, and the booking hands the account's confirmed number (the same national number for all three, so the only difference is what the record already holds).
        const string accountPhone = "+380679876543";
        await BookAgainAsync(DemoHostProdLikeScenario.AccountPhoneStudentEmail, accountPhone);
        await BookAgainAsync(DemoHostProdLikeScenario.NoPhoneStudentEmail, phone: null);
        await BookAgainAsync(DemoHostProdLikeScenario.StudioPhoneStudentEmail, accountPhone);

        Assert.Equal(accountPhone, await PhoneOfAsync(DemoHostProdLikeScenario.AccountPhoneStudentEmail));   // the bug's record is filled
        Assert.Null(await PhoneOfAsync(DemoHostProdLikeScenario.NoPhoneStudentEmail));                       // nothing to hand over
        Assert.Equal(DemoHostProdLikeScenario.StudioTypedPhone, await PhoneOfAsync(DemoHostProdLikeScenario.StudioPhoneStudentEmail));   // the studio's own number is never overwritten
    }

    private async Task BookAgainAsync(string email, string? phone)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>>();
        var user = await users.FindByEmailAsync(email) ?? throw new InvalidOperationException("account not seeded: " + email);
        var tenants = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();
        var tenant = await tenants.FindBySlugAsync(DemoHostProdLikeScenario.TenantSlug, CancellationToken.None) ?? throw new InvalidOperationException("studio not seeded");
        await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.CRM.Application.Commands.ResolveOrCreateLinkedClientHandler>().HandleAsync(
            new FlowOS.Modules.CRM.Application.Commands.ResolveOrCreateLinkedClientCommand(
                new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(tenant.Id.Value), new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(user.Id), email, Phone: phone),
            CancellationToken.None);
    }

    private async Task<string?> PhoneOfAsync(string email)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select phone from crm.clients where lower(email) = @e", connection);
        command.Parameters.AddWithValue("e", email);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? null : (string)value;
    }

    private async Task SeedAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await new DemoHostProdLikeScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private async Task<long> CountAsync(string fromClause)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"select count(*) from {fromClause}", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private void SetEnvironment(string name, string value)
    {
        _savedEnvironment[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }
}
