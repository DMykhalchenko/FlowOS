// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Memberships;

/// <summary>D52-X39 (#11551) — what the buyer types for a gift. A class, because the form's fields bind to it and errors are reported against its members.</summary>
public sealed class GiftPurchaseFields
{
    public string? RecipientName { get; set; }
    public string? Wish { get; set; }
}
