// SPDX-License-Identifier: Apache-2.0

using FlowOS.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace FlowOS.Web.Components.Pages.Practitioner.ContentHub;

internal sealed class EditPlatformContentModel
{
    [Required(ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.TitleRequired))]
    [MaxLength(300, ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.MaxLength))]
    public string? Title { get; set; }

    [Required(ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.SlugRequired))]
    [MaxLength(200, ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.MaxLength))]
    public string? Slug { get; set; }

    public string? MetaTitle { get; set; }
    public string? MetaDescription { get; set; }
    public string? OgImageUrl { get; set; }
}
