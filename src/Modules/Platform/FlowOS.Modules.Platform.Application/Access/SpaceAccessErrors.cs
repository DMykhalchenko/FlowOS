// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Access;

/// <summary>The typed refusals of «Доступи» (DEC-257), as the dot-namespaced keys domain and application errors use.</summary>
public static class SpaceAccessErrors
{
    /// <summary>The tariff and the invoices, the payment providers and deleting a space are the owner's; an administrator is refused on the server.</summary>
    public const string OwnerOnly = "space.owner_only";

    public const string PersonNotFound = "space_member.person_not_found";

    public const string AlreadyMember = "space_member.already_member";

    public const string AlreadyInvited = "space_member.already_invited";

    /// <summary>An account holds one home space (<c>FlowOSUser.TenantId</c> is set once). A person who runs a space of their own cannot also administer another until that changes.</summary>
    public const string PersonHasOwnSpace = "space_member.person_has_own_space";

    public const string NotFound = "space_member.not_found";

    /// <summary>A space is offered to one person at a time (#13414).</summary>
    public const string OwnershipAlreadyOffered = "space_member.ownership_already_offered";

    public const string OwnershipNotOffered = "space_member.ownership_not_offered";

    public const string NotInvited = "space_member.not_invited";

    /// <summary>The person asking for the list is neither the owner nor an administrator of the space.</summary>
    public const string NotAMember = "space_member.not_a_member";
}
