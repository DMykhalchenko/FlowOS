// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// #6652 — the teacher's personal student invitation. Actor-scoped, not tenant-scoped: a studio-less teacher
// is the case this exists for. The page gate is "is a teacher", checked by the caller; nothing here reads a tenant.
public interface ITeacherStudentInvitationClient
{
    Task<string> InviteAsync(PlatformActorId teacherId, string? name, string? contact, CancellationToken cancellationToken);

    Task<IReadOnlyList<PendingTeacherInvitationDto>> GetPendingAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    Task RevokeAsync(PlatformActorId teacherId, TeacherStudentInvitationId invitationId, CancellationToken cancellationToken);

    Task<TeacherInvitationLanding> PreviewAsync(string token, CancellationToken cancellationToken);

    Task AcceptAsync(string token, PlatformActorId actorId, CancellationToken cancellationToken);
}

// TeacherName is what the invitee is shown on the sign-in banner; empty when the teacher has no profile name.
public sealed record TeacherInvitationLanding(TeacherInvitationPreviewState State, string TeacherName, string InviteeName, DateTimeOffset? ExpiresAt = null);

// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves its handler from a fresh DI child scope.
public sealed class TeacherStudentInvitationClient : ITeacherStudentInvitationClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TeacherInvitationRateLimiter _rateLimiter;

    public TeacherStudentInvitationClient(IServiceScopeFactory scopeFactory, TeacherInvitationRateLimiter rateLimiter)
    {
        _scopeFactory = scopeFactory;
        _rateLimiter = rateLimiter;
    }

    public async Task<string> InviteAsync(PlatformActorId teacherId, string? name, string? contact, CancellationToken cancellationToken)
    {
        if (!_rateLimiter.TryAcquireIssue(teacherId))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.InvitationRateLimited);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var token = await scope.ServiceProvider.GetRequiredService<InviteStudentAsTeacherHandler>()
            .HandleAsync(new InviteStudentAsTeacherCommand(teacherId, name, contact), cancellationToken)
            .ConfigureAwait(false);
        return token.Value;
    }

    public async Task<IReadOnlyList<PendingTeacherInvitationDto>> GetPendingAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetPendingStudentInvitationsForTeacherHandler>()
            .HandleAsync(new GetPendingStudentInvitationsForTeacherQuery(teacherId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task RevokeAsync(PlatformActorId teacherId, TeacherStudentInvitationId invitationId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RevokeTeacherStudentInvitationHandler>()
            .HandleAsync(new RevokeTeacherStudentInvitationCommand(teacherId, invitationId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<TeacherInvitationLanding> PreviewAsync(string token, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var preview = await sp.GetRequiredService<PreviewTeacherStudentInvitationHandler>()
            .HandleAsync(new PreviewTeacherStudentInvitationQuery(new TeacherInvitationToken(token)), cancellationToken)
            .ConfigureAwait(false);

        if (preview.TeacherId is not { } teacherId)
            return new TeacherInvitationLanding(preview.State, string.Empty, string.Empty);

        var profile = await sp.GetRequiredService<IPractitionerClient>()
            .GetOwnProfileAsync(teacherId, cancellationToken)
            .ConfigureAwait(false);

        return new TeacherInvitationLanding(preview.State, profile?.DisplayName ?? string.Empty, preview.InviteeName ?? string.Empty, preview.ExpiresAt);
    }

    public async Task AcceptAsync(string token, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AcceptTeacherStudentInvitationHandler>()
            .HandleAsync(new AcceptTeacherStudentInvitationCommand(new TeacherInvitationToken(token), actorId), cancellationToken)
            .ConfigureAwait(false);
    }
}
