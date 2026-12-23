// SPDX-License-Identifier: Apache-2.0

using FlowOS.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace FlowOS.Web.Components.Shared;

internal sealed class InlineCreateModel
{
    [Required(ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.FirstNameRequired))]
    [MaxLength(100)]
    public string? FirstName { get; set; }

    [Required(ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.LastNameRequired))]
    [MaxLength(100)]
    public string? LastName { get; set; }

    [EmailAddress(ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.EmailInvalid))]
    [MaxLength(200)]
    public string? Email { get; set; }

    [MaxLength(50)]
    public string? Phone { get; set; }
}
