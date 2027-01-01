// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Integrations;

/// <summary>One permission this browser gave: who it is for, and until when it lasts.</summary>
public sealed record AdPermissionRow(string RecipientKey, string RecipientName, DateTimeOffset ExpiresAt);

// DEC-456 (#13976): what the visitor allowed for Meta, shown and taken back on the privacy policy. The visitor key is the browser's own random number: nobody signs in here.
public interface IAdPermissionsClient
{
    Task<IReadOnlyList<AdPermissionRow>> ListAsync(Guid visitorKey, CancellationToken cancellationToken);

    Task WithdrawAsync(Guid visitorKey, string recipientKey, CancellationToken cancellationToken);

    /// <summary>The visitor refused marketing in the cookie notice: what this browser left for every recipient is deleted.</summary>
    Task WithdrawAllAsync(Guid visitorKey, CancellationToken cancellationToken);
}
