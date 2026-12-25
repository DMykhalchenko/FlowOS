// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Notifications;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #5248 review (Tesseract) — `POST /notifications/request` (NotificationEndpoints.cs) is a SECOND writer
// of NotificationRequest rows, calling RequestNotificationHandler directly. NotificationsAdminClient's own
// reachability gate (the fix for #5248) lived only on the admin-sheet path, so an authenticated caller of
// this endpoint could still get 201 Created for a Telegram recipient nothing can reach — a stronger false
// success than the panel's own, since it is a green HTTP response rather than a sheet that merely closed.
// This file is the endpoint-level twin of NotificationsAdminClientTests: it exercises the SAME
// IsReachableAsync gate through the actual HTTP route, with real Postgres-backed CRM + Notifications
// schemas (Telegram/Messenger are never touched by either case below — the walk-in client's actor
// resolution returns null before HostChannelReachability's own repositories would be consulted).
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class NotificationRequestEndpointReachabilityTests : IAsyncLifetime
{
    private static readonly TenantId Tenant = new(Guid.Parse("55555555-5555-5555-5555-555555555555"));

    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_notification_request_test_" + Guid.NewGuid().ToString("N");

    private NotificationRequestWebFactory _factory = default!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        var connectionString = _postgres.GetConnectionString(_databaseName);

        // CRM and Notifications share a migration id (#3692) — under one shared history table, whichever
        // migrates second gets its own schema silently skipped. Each module gets its OWN
        // MigrationsHistoryTable schema, matching ScenarioWorld's own fix for exactly this collision.
        await using (var crm = new CrmDbContext(
            new DbContextOptionsBuilder<CrmDbContext>()
                .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "crm"))
                .Options))
            await crm.Database.MigrateAsync();

        await using (var notifications = new NotificationsDbContext(
            new DbContextOptionsBuilder<NotificationsDbContext>()
                .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "notifications"))
                .Options))
            await notifications.Database.MigrateAsync();

        // TenantSuspensionMiddleware runs on every authenticated request and queries PlatformDbContext
        // (ITenantStatusQuery) regardless of which endpoint is being tested — same reason
        // IntegrationsAdminWebFactory repoints it too ("BOTH contexts"). A missing tenant row reads as
        // "not suspended" (GetStatusAsync's FirstOrDefaultAsync returns null), so the table only needs to
        // exist, not be seeded.
        await using (var platform = new PlatformDbContext(
            new DbContextOptionsBuilder<PlatformDbContext>()
                .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
                .Options))
            await platform.Database.MigrateAsync();

        await OutboxSchema.EnsureCreatedAsync(connectionString);

        _factory = new NotificationRequestWebFactory(connectionString);
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task ATelegramRequest_ForAWalkInClientWithNoLinkedActor_IsRefused_AndWritesNoRow()
    {
        var clientId = await AWalkInClientAsync();
        using var client = AuthenticatedClient();

        var response = await client.PostAsJsonAsync("/notifications/request", new RequestNotificationRequest(
            NotificationChannel.Telegram, "telegram.booking.confirmed", $"client:{clientId}", "endpoint-test-1"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("notification.recipient_not_resolved", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var rows = await NotificationRowsAsync("endpoint-test-1");
        Assert.Empty(rows);
    }

    // The control: the same walk-in client, on the ungated Email channel (a mandatory key — a non-mandatory e-mail is off by default, DEC-336), is NOT refused by this gate —
    // without it, a gate that rejected every request (a broken auth wire-up, an always-false stub) would
    // also produce the assertion above.
    [Fact]
    public async Task TheSameWalkInClient_OnEmail_IsNotRefusedByTheReachabilityGate()
    {
        var clientId = await AWalkInClientAsync();
        using var client = AuthenticatedClient();

        var response = await client.PostAsJsonAsync("/notifications/request", new RequestNotificationRequest(
            NotificationChannel.Email, "booking.confirmed", $"client:{clientId}", "endpoint-test-2"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var rows = await NotificationRowsAsync("endpoint-test-2");
        var row = Assert.Single(rows);
        Assert.Equal(NotificationDeliveryStatus.Requested, row.Status);
    }

    private async Task<Guid> AWalkInClientAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CrmDbContext>();

        var client = Client.Create(Tenant, "Walk-In", "Client", $"{Guid.NewGuid():N}@example.test", null, gdprConsentGiven: true);
        db.Add(client);
        await db.SaveChangesAsync();

        return client.Id.Value;
    }

    private async Task<List<NotificationRequest>> NotificationRowsAsync(string correlationKey)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
        return await db.Notifications.Where(n => n.CorrelationKey == correlationKey).ToListAsync();
    }

    private HttpClient AuthenticatedClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.UserIdHeader, Guid.NewGuid().ToString());
        client.DefaultRequestHeaders.Add(IntegrationsAdminAuthHandler.TenantHeader, Tenant.Value.ToString());
        return client;
    }
}

// Repoints CRM + Notifications at the real container; every other module keeps whatever real-but-
// unmigrated connection string FlowOSWebFactory's own Configuration() already assigns it, which is fine —
// neither test here reaches Telegram or Messenger (the walk-in client's actor resolution returns null
// before HostChannelReachability's own repositories are ever consulted).
internal sealed class NotificationRequestWebFactory : FlowOSWebFactory
{
    public NotificationRequestWebFactory(string connectionString) : base(connectionString) { }

    protected override void ConfigureContexts(IServiceCollection services)
    {
        Repoint<CrmDbContext>(services);
        Repoint<NotificationsDbContext>(services);
        Repoint<PlatformDbContext>(services);

        services.AddAuthentication(IntegrationsAdminAuthHandler.SchemeName)
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, IntegrationsAdminAuthHandler>(
                IntegrationsAdminAuthHandler.SchemeName, _ => { });
        services.PostConfigure<Microsoft.AspNetCore.Authentication.AuthenticationOptions>(options =>
        {
            options.DefaultAuthenticateScheme = IntegrationsAdminAuthHandler.SchemeName;
            options.DefaultChallengeScheme = IntegrationsAdminAuthHandler.SchemeName;
            options.DefaultScheme = IntegrationsAdminAuthHandler.SchemeName;
        });
    }
}
