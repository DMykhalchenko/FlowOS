// SPDX-License-Identifier: Apache-2.0

using FlowOS.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace FlowOS.Web.Components.Pages.Practitioner.ContentHub;

internal sealed class EditPlatformContentModel
{
    [Required]
    [MaxLength(300)]
    public string? Title { get; set; }

    [Required]
    [MaxLength(200)]
    public string? Slug { get; set; }

    public string? MetaTitle { get; set; }
    public string? MetaDescription { get; set; }
    public string? OgImageUrl { get; set; }
}
