// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #12204 — the accounts the «host-bookable-stand» state seeds hold a confirmed synthetic phone, so the shell does not hold them on «Безпека» (DEC-432 item 3) after a reset.
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class BookableStandScenarioTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_stand_seed_" + Guid.NewGuid().ToString("N");
    private const string StandSecret = "stand-secret-for-the-bookable-stand-test-0123456789ab";

    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-pays-seed-media", Guid.NewGuid().ToString("N")));
        SetEnvironment("ConnectionStrings__Platform", _connectionString);
        SetEnvironment("ConnectionStrings__Integrations", _connectionString);
        SetEnvironment("VerificationStand__Secret", StandSecret);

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
    public async Task Seed_ConfirmsTheSyntheticPhoneOfTheHostTheStudentAndThePayer()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await new DemoBookableStandScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);

        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        foreach (var email in new[] { DemoBookableStandScenario.HostEmail, DemoBookableStandScenario.StudentEmail, DemoBookableStandScenario.PayerEmail })
        {
            var user = await users.FindByEmailAsync(email);
            Assert.NotNull(user);
            Assert.True(user.PhoneNumberConfirmed, email);
        }
    }

    private void SetEnvironment(string name, string value)
    {
        _savedEnvironment[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }
}
