// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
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
    public async Task AnonymousLookups_PastThePerIpLimit_AreRefusedWithTheTypedError()
    {
        using var limited = _factory.WithWebHostBuilder(b =>
            b.UseSetting("RateLimiting:TeacherInvitation:LookupPerIpPermitLimit", "1"));
        var token = await IssueInvitationAsync(limited);
        using var client = limited.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var first = await client.GetAsync($"/invite/{Uri.EscapeDataString(token)}");
        var second = await client.GetAsync($"/invite/{Uri.EscapeDataString(token)}");

        Assert.DoesNotContain("invitation_rate_limited", first.Headers.Location?.OriginalString);
        Assert.Contains(
            Uri.EscapeDataString(DomainErrorCodes.Relationships.InvitationRateLimited),
            second.Headers.Location?.OriginalString);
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
