// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Payments;
using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// FlowOS#11172 — when the stand carries a LiqPay SANDBOX pair (VerificationStand:LiqPaySandbox{Public,Private}Key), the `student-payments` scenario connects it instead of the declared placeholder, so the studio's rail can
// charge and the booking link offers the card row. The values below are fake and never leave this test; the test reads only the two flags the app derives from the stored credential, never a key.
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class StudentPaymentsSandboxRailTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_paysbox_seed_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-paysbox-seed-media", Guid.NewGuid().ToString("N")));
        SetEnvironment("ConnectionStrings__Platform", _connectionString);
        SetEnvironment("ConnectionStrings__Integrations", _connectionString);
        SetEnvironment("VerificationStand__LiqPaySandboxPublicKey", "sandbox_i00000000000");
        SetEnvironment("VerificationStand__LiqPaySandboxPrivateKey", "sandbox_fake_private_key_for_the_test_only");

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
    public async Task WithASandboxPairInTheStandSettings_TheStudiosRailIsConnectedAndCanCharge()
    {
        await using (var scope = _factory.Services.CreateAsyncScope())
            await new DemoStudentPaymentsScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);

        await using var read = _factory.Services.CreateAsyncScope();
        var tenant = await read.ServiceProvider.GetRequiredService<ITenantRepository>()
            .FindBySlugAsync(DemoStudentPaymentsScenario.TenantSlug, CancellationToken.None);
        var connections = await read.ServiceProvider.GetRequiredService<GetPaymentProviderConnectionsQueryHandler>()
            .HandleAsync(new GetPaymentProviderConnectionsQuery(ConnectionOwner.Studio(tenant!.Id)), CancellationToken.None);

        var rail = Assert.Single(connections);
        Assert.Equal("Connected", rail.Status);
        Assert.False(rail.IsDemoPlaceholder);
        Assert.True(BookingPaymentFlowResolver.AnyConnectedRailCanCharge(connections));
    }

    private void SetEnvironment(string name, string value)
    {
        _savedEnvironment[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }
}
