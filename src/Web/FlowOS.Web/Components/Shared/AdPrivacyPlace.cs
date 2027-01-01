// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// <summary>Where the link «Приватність і реклама» stands.</summary>
public enum AdPrivacyPlace
{
    /// <summary>Over the photo of the phone page (boards SpacePublicAdLink, PublicProfileAdLink).</summary>
    Hero,

    /// <summary>The last of the quiet links under the schedule (boards DeskSpacePublicAdLink, DeskPublicAdLink).</summary>
    Quiet,

    /// <summary>The end of the consent line of a form (boards SpaceBookAdConsent, EventBookAdConsent, BuyPlanAdConsent, TeacherBuyPlanGiftAdConsent).</summary>
    Sentence,

    /// <summary>In the place of the consent line, where the form has none (board SpaceBookSignedInAdConsent).</summary>
    Alone,
}
