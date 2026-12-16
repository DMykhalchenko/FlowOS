// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #6666 — the register path runs ActivateStudentFacetCommand before spending a teacher's invitation
/// (#6652); the signed-in path only opened the edge. An account with no StudentProfile (teacher-only or
/// legacy) therefore became somebody's student without a Student facet. Drives the real
/// <c>/invite/{token}/accept</c> endpoint, because a test asserting the handler alone would stay green while the
/// door stayed as it was.
/// </summary>
public sealed class TeacherInviteSignedInAcceptEndpointTests(ActivateTeacherWebFactory factory)
    : IClassFixture<ActivateTeacherWebFactory>
{
    private readonly ActivateTeacherWebFactory _factory = factory.ResetPlatformStore();

    [Fact]
    public async Task SignedInAccountWithoutStudentProfile_AcceptingATeacherInvite_GainsTheStudentFacetAndTheEdge()
    {
        var teacherId = PlatformActorId.From(Guid.NewGuid());
        var token = await IssueInvitationAsync(teacherId);
        var userId = await SeedUserWithoutStudentProfileAsync();

        var response = await SendInviteAsync(token, userId);

        Assert.Equal("/me/feed", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var students = scope.ServiceProvider.GetRequiredService<IStudentProfileRepository>();
        var studentId = PlatformActorId.From(userId);
        Assert.NotNull(await students.FindByActorAsync(studentId, CancellationToken.None));

        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByIdAsync(userId.ToString());
        Assert.True(await users.IsInRoleAsync(user!, FlowOSRoles.Student));

        var edges = scope.ServiceProvider.GetRequiredService<IEdgeRepository>();
        Assert.NotNull(await edges.FindTeacherEdgeAsync(teacherId, studentId, CancellationToken.None));
    }

    [Fact]
    public async Task SignedInAccountWithAStudentProfile_AcceptingATeacherInvite_KeepsItsOwnName()
    {
        var teacherId = PlatformActorId.From(Guid.NewGuid());
        var token = await IssueInvitationAsync(teacherId);
        var userId = await SeedUserWithoutStudentProfileAsync();

        using (var scope = _factory.Services.CreateScope())
        {
            var students = scope.ServiceProvider.GetRequiredService<IStudentProfileRepository>();
            await students.AddAsync(StudentProfile.Provision(PlatformActorId.From(userId), "Оксана Ткач"), CancellationToken.None);
            await students.SaveChangesAsync(CancellationToken.None);
        }

        var response = await SendInviteAsync(token, userId);

        Assert.Equal("/me/feed", response.Headers.Location?.OriginalString);

        using var check = _factory.Services.CreateScope();
        var profile = await check.ServiceProvider.GetRequiredService<IStudentProfileRepository>()
            .FindByActorAsync(PlatformActorId.From(userId), CancellationToken.None);
        Assert.Equal("Оксана Ткач", profile!.DisplayName);
    }

    private async Task<HttpResponseMessage> SendInviteAsync(string token, Guid userId)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var request = new HttpRequestMessage(HttpMethod.Post, $"/invite/{Uri.EscapeDataString(token)}/accept");
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());
        return await client.SendAsync(request);
    }

    private async Task<string> IssueInvitationAsync(PlatformActorId teacherId)
    {
        using var scope = _factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<ITeacherStudentInvitationRepository>();
        var invitation = TeacherStudentInvitation.Issue(teacherId, "Марія", "maria@example.com", DateTimeOffset.UtcNow);
        await repository.AddAsync(invitation, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
        return invitation.Token.Value;
    }

    private async Task<Guid> SeedUserWithoutStudentProfileAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var email = $"invited-{Guid.NewGuid():N}@flowos.local";
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = true;
        var created = await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        return user.Id;
    }
}
