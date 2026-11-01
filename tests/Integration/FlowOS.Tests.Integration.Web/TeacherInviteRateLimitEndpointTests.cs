// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #6663 — <c>/invite/{token}</c> is anonymous, so its brake is per source IP. Drives the real door: a
/// limiter unit test stays green if the endpoint never consults the limiter.
/// </summary>
public sealed class TeacherInviteRateLimitEndpointTests(ActivateTeacherWebFactory factory)
    : IClassFixture<ActivateTeacherWebFactory>
{
    private readonly ActivateTeacherWebFactory _factory = factory.ResetPlatformStore();

    [Fact]
    public async Task AnonymousLookups_PastThePerIpLimit_AreRefusedOnThePage()
    {
        using var limited = _factory.WithWebHostBuilder(b =>
            b.UseSetting("RateLimiting:TeacherInvitation:LookupPerIpPermitLimit", "1"));
        var token = await IssueInvitationAsync(limited);
        using var client = limited.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var first = await (await client.GetAsync($"/invite/{Uri.EscapeDataString(token)}")).Content.ReadAsStringAsync();
        var second = await (await client.GetAsync($"/invite/{Uri.EscapeDataString(token)}")).Content.ReadAsStringAsync();

        Assert.DoesNotContain("invite-error", first);
        Assert.Contains("invite-error", second);
    }

    [Fact]
    public async Task APendingInvitation_RendersTheInvitePage_WithAKeyThatPostsTheAcceptance()
    {
        var token = await IssueInvitationAsync(_factory);
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync($"/invite/{Uri.EscapeDataString(token)}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"action=\"/invite/{Uri.EscapeDataString(token)}/accept\"", body);
        Assert.DoesNotContain("invite-why", body);
    }

    [Fact]
    public async Task ARevokedInvitation_RendersTheReasonScreen_NotARedirect()
    {
        var token = await IssueInvitationAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<ITeacherStudentInvitationRepository>();
            var invitation = await repository.FindByTokenAsync(new TeacherInvitationToken(token), CancellationToken.None);
            invitation!.Revoke(invitation.ExpiresAt.AddDays(-1));
            await repository.SaveChangesAsync(CancellationToken.None);
        }

        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync($"/invite/{Uri.EscapeDataString(token)}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("invite-why", body);
        Assert.DoesNotContain("/accept", body);
    }

    private static async Task<string> IssueInvitationAsync(WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITeacherStudentInvitationRepository>();
        var invitation = TeacherStudentInvitation.Issue(
            PlatformActorId.From(Guid.NewGuid()), "Марія", "maria@example.com", DateTimeOffset.UtcNow);
        await repository.AddAsync(invitation, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
        return invitation.Token.Value;
    }
}
