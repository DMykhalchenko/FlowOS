// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// An operator records that they discharged — or refused — a privacy request (#3860).
/// </summary>
/// <remarks>
/// This command records work that happened OUTSIDE the system. It performs no erasure and no export:
/// what to erase versus anonymise per module is an unresolved owner ruling, and a command that quietly
/// deleted across Booking, Attendance, CRM, Payments and the trust ledger would be pre-empting it
/// irreversibly. Until that ruling exists, the honest mechanism is a human doing the work and the product
/// keeping an auditable record of who did it and when.
/// </remarks>
public sealed record ResolvePrivacyRequestCommand(
    PrivacyRequestId RequestId,
    bool Completed,
    string ResolvedBy,
    string? Note,
    string? ArtifactReference = null);

public sealed class ResolvePrivacyRequestHandler
{
    private readonly IPrivacyRequestRepository _repository;

    public ResolvePrivacyRequestHandler(IPrivacyRequestRepository repository) => _repository = repository;

    public async Task HandleAsync(ResolvePrivacyRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await _repository.FindByIdAsync(command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("privacy.request_not_found");

        if (command.Completed)
            request.Complete(command.ResolvedBy, command.Note, DateTimeOffset.UtcNow, command.ArtifactReference);
        else
            request.Reject(command.ResolvedBy, command.Note ?? string.Empty, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
