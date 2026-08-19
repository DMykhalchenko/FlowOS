// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record AcceptCollaborationCommand(CollaborationId Id);
public sealed record DeclineCollaborationCommand(CollaborationId Id);
public sealed record WithdrawCollaborationCommand(CollaborationId Id);
public sealed record PauseCollaborationCommand(CollaborationId Id);
public sealed record ResumeCollaborationCommand(CollaborationId Id);
public sealed record EndCollaborationCommand(CollaborationId Id, string ReasonCode);
public sealed record GrantPorukaCommand(CollaborationId Id, bool IsEmergingTalent);

public sealed class AcceptCollaborationHandler(IStudioCollaborationRepository repository)
{
    public async Task<CollaborationDto> HandleAsync(AcceptCollaborationCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.Accept();
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CollaborationDto.From(collaboration);
    }
}

public sealed class DeclineCollaborationHandler(IStudioCollaborationRepository repository)
{
    public async Task<CollaborationDto> HandleAsync(DeclineCollaborationCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.Decline();
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CollaborationDto.From(collaboration);
    }
}

public sealed class WithdrawCollaborationHandler(IStudioCollaborationRepository repository)
{
    public async Task<CollaborationDto> HandleAsync(WithdrawCollaborationCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.Withdraw();
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CollaborationDto.From(collaboration);
    }
}

public sealed class PauseCollaborationHandler(IStudioCollaborationRepository repository)
{
    public async Task<CollaborationDto> HandleAsync(PauseCollaborationCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.Pause();
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CollaborationDto.From(collaboration);
    }
}

public sealed class ResumeCollaborationHandler(IStudioCollaborationRepository repository)
{
    public async Task<CollaborationDto> HandleAsync(ResumeCollaborationCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.Resume();
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CollaborationDto.From(collaboration);
    }
}

public sealed class EndCollaborationHandler(IStudioCollaborationRepository repository)
{
    public async Task<CollaborationDto> HandleAsync(EndCollaborationCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.End(command.ReasonCode);
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CollaborationDto.From(collaboration);
    }
}

public sealed class GrantPorukaHandler(IStudioCollaborationRepository repository)
{
    public async Task<CollaborationDto> HandleAsync(GrantPorukaCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.GrantPoruka(command.IsEmergingTalent);
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CollaborationDto.From(collaboration);
    }
}
