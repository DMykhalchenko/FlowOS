// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Relationships;

// «Попросити контакти», the ASKER's side (DEC-422, D52-V3, #11042). Relationships knows no tenant, and a ContactRequest is platform-owned, so no tenant filter protects a read or a write by the asker: THIS client is where the right
// to ask is proved, before the handler is ever reached. The asker is derived from the verified principal and the space, never from a parameter a caller composes: a space is the one the viewer owns or administers, a teacher is the viewer.
//
//   a SPACE   — the viewer owns or administers it (ISpaceAuthority, DEC-257) AND the person is a linked client of it that it has not blocked and whose data has not been erased (ITenantWriteBasis);
//   a TEACHER — an open TeacherStudentEdge between them (INV-REL-007: a revoked channel is terminal).
//
// Fail closed: a proof that cannot be read answers «no», for the state as much as for the send, because the state handler has no tenant filter either. Behind Release.Account.SpaceContactSharing (DEC-422 item 9): with it off
// the state reads None and nothing is sent. A refusal to send answers ONE code, relationships.contact_asker_invalid («could not send»), so it reveals neither that the person exists nor why.
public interface IContactAskClient
{
    Task<ContactAskState> GetStateForSpaceAsync(PlatformActorId viewer, TenantId space, PlatformActorId student, CancellationToken cancellationToken);

    Task<ContactAskState> GetStateForTeacherAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken);

    Task<ContactRequestId> SendForSpaceAsync(PlatformActorId viewer, TenantId space, PlatformActorId student, string? reason, CancellationToken cancellationToken);

    Task<ContactRequestId> SendForTeacherAsync(PlatformActorId teacher, PlatformActorId student, string? reason, CancellationToken cancellationToken);
}

// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves what it needs from a fresh DI child scope.
public sealed class ContactAskClient : IContactAskClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IReleaseFlagGate _release;
    private readonly ILogger<ContactAskClient> _logger;

    public ContactAskClient(IServiceScopeFactory scopeFactory, IReleaseFlagGate release, ILogger<ContactAskClient> logger)
    {
        _scopeFactory = scopeFactory;
        _release = release;
        _logger = logger;
    }

    private bool Enabled => _release.IsEnabled(ReleaseFlags.AccountSpaceContactSharing);

    public async Task<ContactAskState> GetStateForSpaceAsync(PlatformActorId viewer, TenantId space, PlatformActorId student, CancellationToken cancellationToken)
    {
        if (!Enabled)
            return ContactAskState.None;

        await using var scope = _scopeFactory.CreateAsyncScope();
        if (!await MaySpaceAskAsync(scope.ServiceProvider, viewer, space, student, cancellationToken).ConfigureAwait(false))
            return ContactAskState.None;

        return await StateAsync(scope.ServiceProvider, ContactAskerRef.Space(space.Value), student, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ContactAskState> GetStateForTeacherAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken)
    {
        if (!Enabled)
            return ContactAskState.None;

        await using var scope = _scopeFactory.CreateAsyncScope();
        if (!await MayTeacherAskAsync(scope.ServiceProvider, teacher, student, cancellationToken).ConfigureAwait(false))
            return ContactAskState.None;

        return await StateAsync(scope.ServiceProvider, ContactAskerRef.Teacher(teacher.Value), student, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ContactRequestId> SendForSpaceAsync(PlatformActorId viewer, TenantId space, PlatformActorId student, string? reason, CancellationToken cancellationToken)
    {
        if (!Enabled)
            throw Refused();

        await using var scope = _scopeFactory.CreateAsyncScope();
        if (!await MaySpaceAskAsync(scope.ServiceProvider, viewer, space, student, cancellationToken).ConfigureAwait(false))
            throw Refused();

        return await scope.ServiceProvider.GetRequiredService<SendContactRequestHandler>()
            .HandleAsync(new SendContactRequestCommand(ContactAskerRef.Space(space.Value), viewer, student, reason), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ContactRequestId> SendForTeacherAsync(PlatformActorId teacher, PlatformActorId student, string? reason, CancellationToken cancellationToken)
    {
        if (!Enabled)
            throw Refused();

        await using var scope = _scopeFactory.CreateAsyncScope();
        if (!await MayTeacherAskAsync(scope.ServiceProvider, teacher, student, cancellationToken).ConfigureAwait(false))
            throw Refused();

        return await scope.ServiceProvider.GetRequiredService<SendContactRequestHandler>()
            .HandleAsync(new SendContactRequestCommand(ContactAskerRef.Teacher(teacher.Value), teacher, student, reason), cancellationToken).ConfigureAwait(false);
    }

    private static InvalidOperationException Refused() => new(DomainErrorCodes.Relationships.ContactAskerInvalid);

    private static Task<ContactAskState> StateAsync(IServiceProvider services, ContactAskerRef asker, PlatformActorId student, CancellationToken cancellationToken)
        => services.GetRequiredService<GetContactAskStateHandler>().HandleAsync(new GetContactAskStateQuery(asker, student), cancellationToken);

    private async Task<bool> MaySpaceAskAsync(IServiceProvider services, PlatformActorId viewer, TenantId space, PlatformActorId student, CancellationToken cancellationToken)
    {
        try
        {
            return await services.GetRequiredService<ISpaceAuthority>().IsOwnerOrAdminAsync(viewer, space, cancellationToken).ConfigureAwait(false)
                && await services.GetRequiredService<ITenantWriteBasis>().IsLinkedClientAsync(space, student, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Failing closed is right, but a broken registration or a database that is down must not read, to everyone, as «this space may not ask» with nothing in a log: the day the button vanishes for every space there is a line to find.
            // The space and the cause, never a person's id.
            _logger.LogWarning(ex, "The proof of the right to ask for space {Space} could not be read; answering no", space.Value);
            return false;
        }
    }

    private async Task<bool> MayTeacherAskAsync(IServiceProvider services, PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken)
    {
        try
        {
            return await services.GetRequiredService<IsOpenTeacherEdgeHandler>()
                .HandleAsync(new IsOpenTeacherEdgeQuery(teacher, student), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The proof of an open teacher edge could not be read; answering no");
            return false;
        }
    }
}
