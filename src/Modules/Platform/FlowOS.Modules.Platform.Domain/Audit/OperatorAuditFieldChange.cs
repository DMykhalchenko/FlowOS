// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Audit;

// DEC-306 / D34-A2 — one «було → стало» of an audit entry: a field of the subject and its value before and after. The trail has no personal
// data of students, and a free-text value is where it would creep in, so a field is one the registry names (OperatorAuditFields) and a value is a
// short state word, never a name, a phone or a message.
public sealed record OperatorAuditFieldChange(string Field, string? Before, string? After)
{
    public const int MaxValueLength = 64;
}

public static class OperatorAuditFields
{
    // The status of a studio: Active · Suspended · Deactivated.
    public const string TenantStatus = "tenant.status";

    // «true» / «false»: a person locked by an operator, marked as an internal account, hidden from the catalogue.
    public const string UserLocked = "user.locked";
    public const string UserInternal = "user.internal";
    public const string PractitionerCatalogueHidden = "practitioner.catalogue_hidden";
    // «true» / «false»: the platform flag «verified» of a sign-in provider (DEC-321).
    public const string SignInProviderVerified = "sign_in_provider.verified";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        TenantStatus, UserLocked, UserInternal, PractitionerCatalogueHidden, SignInProviderVerified,
    };

    public const string True = "true";
    public const string False = "false";
}
