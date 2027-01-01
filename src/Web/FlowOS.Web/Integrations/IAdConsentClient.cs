// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Integrations;

/// <summary>What the notice needs: a key of the recipient for the visitor's browser and the name it says.</summary>
public sealed record AdConsentAsk(string RecipientKey, string RecipientName);

// DEC-456 (#13976): the visitor's side of Meta conversions.
public interface IAdConsentClient
{
    /// <summary>Null when nobody is to be asked: the flag is off, the page has no owner to ask for, or the owner's connection is not on.</summary>
    Task<AdConsentAsk?> AskForAsync(AdPage page, CancellationToken cancellationToken);

    /// <summary>The visitor pressed «Дозволити».</summary>
    Task AllowAsync(AdPage page, Guid visitorKey, string clickId, string? userAgent, CancellationToken cancellationToken);

    /// <summary>The visitor pressed «Не дозволяти» and the browser already has a key: what it allowed earlier is deleted.</summary>
    Task RefuseAsync(AdPage page, Guid visitorKey, CancellationToken cancellationToken);
}
