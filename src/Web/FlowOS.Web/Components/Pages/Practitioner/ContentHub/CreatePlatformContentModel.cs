// SPDX-License-Identifier: Apache-2.0

using FlowOS.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace FlowOS.Web.Components.Pages.Practitioner.ContentHub;

internal sealed class CreatePlatformContentModel
{
    [Required]
    [MaxLength(300)]
    public string? Title { get; set; }

    [Required]
    [MaxLength(200)]
    public string? Slug { get; set; }
}
