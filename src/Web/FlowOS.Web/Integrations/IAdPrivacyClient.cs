// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Integrations;

/// <summary>Whose ad brought the visitor: the recipient's key for the browser, the name the window says, and the click mark of this visit.</summary>
public sealed record AdPrivacyOwner(string RecipientKey, string Name, bool IsTeacher, string ClickId);

// DEC-456 (#13976): the visitor's side of Meta conversions. What the browser itself knows (the switch, a refusal in the cookie notice) is read by the browser module ad-privacy.
public interface IAdPrivacyClient
{
    /// <summary>The owner whose ad opened this visit; null when there is nothing to count: no ad, a country where nothing is sent, the flag or the owner's connection off.</summary>
    Task<AdPrivacyOwner?> ArrivedForAsync(CancellationToken cancellationToken);

    /// <summary>The same owner, and only when the page is theirs: an ad of one space says nothing on the page of another.</summary>
    Task<AdPrivacyOwner?> OwnerOfAsync(AdPage page, CancellationToken cancellationToken);

    /// <summary>The visitor switched it off: what this browser left for the recipient is deleted.</summary>
    Task TurnOffAsync(string recipientKey, Guid visitorKey, CancellationToken cancellationToken);
}
