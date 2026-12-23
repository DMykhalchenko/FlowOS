// SPDX-License-Identifier: Apache-2.0

using FlowOS.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace FlowOS.Web.Components.Pages.Admin.Shop;

internal sealed class CreateProductModel
{
    [Required(ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.NameRequired))]
    [MaxLength(200)]
    public string? Name { get; set; }

    [Required(ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.CategoryRequired))]
    [MaxLength(100)]
    public string? Category { get; set; }

    [Required(ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.PriceRequired))]
    public string? PriceText { get; set; }

    [Required(ErrorMessageResourceType = typeof(ValidationMessages), ErrorMessageResourceName = nameof(ValidationMessages.StockRequired))]
    public string? StockText { get; set; }
}
