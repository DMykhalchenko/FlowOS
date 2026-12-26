// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Hiding;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Practitioner.Application.PlatformAdmin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Platform;

public sealed record PractitionersResult<T>(T? Value, string? Error)
{
    public bool Ok => Error is null;

    public static PractitionersResult<T> Success(T value) => new(value, null);

    public static PractitionersResult<T> Fail(string error) => new(default, error);
}

/// <summary>A page of the directory with the catalogue-hidden actors among its rows (#6043) — read together, so a page is never shown with a guess about who is hidden.</summary>
public sealed record OperatorPractitionerList(PractitionerPage Page, IReadOnlySet<Guid> CatalogueHidden);

/// <summary>
/// The platform operator's practitioner directory (#5980) and its one action, the catalogue hide (#6043).
/// DEC-139 §5 keeps operator hiding out of <c>PractitionerProfile.Suspend()</c>: the hide goes through the
/// hiding layer and never touches the practitioner's own profile.
/// </summary>
public interface IPractitionersAdminClient
{
    Task<PractitionersResult<OperatorPractitionerList>> ListAsync(string? term, int skip, string operatorId, CancellationToken cancellationToken);

    Task<PractitionersResult<bool>> HideFromCatalogueAsync(Guid actorId, string reason, string displayReason, string operatorId, CancellationToken cancellationToken);

    Task<PractitionersResult<bool>> RestoreToCatalogueAsync(Guid actorId, string reason, string operatorId, CancellationToken cancellationToken);

    // D49-D7a — takes ONE own discipline off the teacher's /p, with a reason (≥10 characters). The operator audit entry is written from the
    // event the aggregate raises (ADR-0022), so a take-down that did not commit leaves no entry.
    Task<PractitionersResult<bool>> TakeDownOwnDisciplineAsync(Guid profileId, string disciplineName, string reason, string operatorId, CancellationToken cancellationToken);

    /// <summary>«Написати викладачу» (#13552): a message into the teacher's thread «Підтримка FlowOS»; the reason goes to the Audit only.</summary>
    Task<PractitionersResult<Guid>> WriteAsync(Guid actorId, string text, string reason, string operatorId, CancellationToken cancellationToken);

    Task<string?> GetOperatorFirstNameAsync(string operatorId, CancellationToken cancellationToken);
}
