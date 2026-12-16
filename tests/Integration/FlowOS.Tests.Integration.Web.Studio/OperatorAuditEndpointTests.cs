// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5971 — the gate on the operator endpoints still holds now that they write to the audit trail: a studio
/// Host is refused, the studio is untouched, and no entry is written.
/// </summary>
/// <remarks>
/// The SUCCESS path is deliberately not here. It needs a real database — the in-memory provider cannot load a
/// <c>Tenant</c> — and lives in <c>OperatorAuditTransactionTests</c> (handler + repository + Postgres) and, for
/// the HTTP door itself, in the staging verification recorded on the PR. Naming the gap beats a test that
/// passes by not running the handler.
/// </remarks>
public sealed class OperatorAuditEndpointTests(IntegrationsAdminWebFactory factory) : IClassFixture<IntegrationsAdminWebFactory>
{
    private static readonly Guid OperatorAccount = Guid.Parse("5971aaaa-0000-4000-8000-000000000001");

    private readonly IntegrationsAdminWebFactory _factory = factory.ResetPlatformStore();

    [Fact]
    public async Task SuspendingAStudio_WithoutThePlatformAdminRole_IsRefused_AndWritesNoEntry()
    {
        var studio = await SeedTenantAsync();
        // No redirect following: an unauthorised request is answered by a redirect to sign-in, and the client
        // would otherwise follow it to the login page and report 200 — a refusal that reads as a success.
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.SendAsync(Suspend(studio, role: "Host", reason: "x"));

        Assert.True(
            response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"a studio Host must not suspend a studio — got {(int)response.StatusCode}");
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        // A projection, not the entity: the in-memory provider cannot materialise a Tenant (its optional
        // Coordinates complex property has no in-memory shape), and the status is all this needs.
        Assert.Equal(TenantStatus.Active, await db.Tenants.Where(t => t.Id == new TenantId(studio)).Select(t => t.Status).SingleAsync());
        Assert.Empty(await db.Set<OperatorAuditEntry>().ToListAsync());
    }

    private async Task<Guid> SeedTenantAsync()
    {
        var id = Guid.NewGuid();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        db.Tenants.Add(Tenant.Create(new TenantId(id), "Studio", $"s-{id:N}"[..20]));
        await db.SaveChangesAsync();
        return id;
    }

    private static HttpRequestMessage Suspend(Guid studio, string role, string reason)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/admin/tenants/{studio}/suspend")
        {
            Content = JsonContent.Create(new { reason }),
        };
        request.Headers.Add(IntegrationsAdminAuthHandler.UserIdHeader, OperatorAccount.ToString());
        request.Headers.Add(IntegrationsAdminAuthHandler.RoleHeader, role);
        return request;
    }
}
