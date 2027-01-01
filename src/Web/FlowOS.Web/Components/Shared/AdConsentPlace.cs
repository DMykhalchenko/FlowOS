// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// <summary>Where the Meta notice stands on its page.</summary>
public enum AdConsentPlace
{
    /// <summary>Over the foot of the page, at every width.</summary>
    Page,

    /// <summary>In the booking sheet, and only below 1024 px, where the sheet covers the page.</summary>
    InSheet,

    /// <summary>Over the foot of a page that has a booking sheet: only from 1024 px, below it the sheet asks.</summary>
    BesideSheet,
}
