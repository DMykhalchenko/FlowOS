// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Conversations;

/// <summary>
/// The founder's account that writes the welcome in «Підтримка FlowOS» (D52-X60a, #12102). Bound from <c>FounderWelcome</c>; the value lives in each stand's env
/// (<c>FounderWelcome__AccountId</c>), never in a tracked file.
/// </summary>
/// <remarks>
/// <b>Absent means off, and off is a normal state</b> (the shape of <c>IndexNowOptions</c>): with no account nothing is sent, whatever the release flag says. A sent
/// welcome is logged by <see cref="FounderWelcome"/>, so on a stand with the flag on, no such line after a sign-up means the account is not set.
/// </remarks>
public sealed class FounderWelcomeOptions
{
    internal const string SectionName = "FounderWelcome";

    /// <summary>The founder's platform account (its user id). Empty disables the welcome.</summary>
    public Guid? AccountId { get; set; }

    internal bool IsConfigured => AccountId is { } id && id != Guid.Empty;
}
