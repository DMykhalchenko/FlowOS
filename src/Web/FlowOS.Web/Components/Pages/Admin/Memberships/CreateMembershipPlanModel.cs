// SPDX-License-Identifier: Apache-2.0

using FlowOS.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace FlowOS.Web.Components.Pages.Admin.Memberships;

internal sealed class CreateMembershipPlanModel
{
    [Required(ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.NameRequired))]
    [MaxLength(128, ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.NameMaxLength))]
    public string? Name { get; set; }

    public string? VisitsText { get; set; }

    [Required(ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.ValidityDaysRequired))]
    public string? ValidityDaysText { get; set; }

    [Required(ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.PriceRequired))]
    public string? PriceText { get; set; }

    public string? PauseDaysText { get; set; }

    public string? FirstVisitWithinText { get; set; }

    public string? GiftMonthsText { get; set; }

    public string? SeatsText { get; set; }

    public string? TermsText { get; set; }
}
