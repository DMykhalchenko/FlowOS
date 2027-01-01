// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Memberships;

/// <summary>What the buyer of a gift types and why it cannot be sold yet (boards BuyPlanGift, BuyPlanGiftErrors), for the page of the site and the screen of the app.</summary>
public sealed class GiftForm
{
    private readonly IStringLocalizer<PublicResource> _words;
    private readonly ValidationMessageStore _errors;

    public GiftForm(IStringLocalizer<PublicResource> words, string? recipientName = null, string? wish = null)
    {
        _words = words;
        Fields = new GiftPurchaseFields { RecipientName = recipientName, Wish = wish };
        Context = new EditContext(Fields);
        _errors = new ValidationMessageStore(Context);
        Context.OnFieldChanged += ClearError;
        Context.OnValidationRequested += Judge;
    }

    public GiftForm(IStringLocalizer<PublicResource> words, MembershipPurchaseGiftDto? from)
        : this(words, from?.RecipientName, from?.Wish)
    {
    }

    public EditContext Context { get; }

    public GiftPurchaseFields Fields { get; }

    /// <summary>The name was refused by the sale itself.</summary>
    public void RefuseRecipient()
    {
        AddRecipientError();
        Context.NotifyValidationStateChanged();
    }

    // The pay key asks the form to validate, so FlowFormSummary moves the focus to the first field that cannot be sold (D45-V3).
    private void Judge(object? sender, ValidationRequestedEventArgs e)
    {
        _errors.Clear();
        if (string.IsNullOrWhiteSpace(Fields.RecipientName))
            AddRecipientError();

        if (Fields.Wish?.Trim() is { Length: > MembershipGift.WishMaxLength } wish)
            _errors.Add(Context.Field(nameof(GiftPurchaseFields.Wish)), _words["Purchase.Gift.WishTooLong", MembershipGift.WishMaxLength, wish.Length].Value);

        Context.NotifyValidationStateChanged();
    }

    private void AddRecipientError() =>
        _errors.Add(Context.Field(nameof(GiftPurchaseFields.RecipientName)), _words["Purchase.Gift.RecipientRequired"].Value);

    private void ClearError(object? sender, FieldChangedEventArgs e)
    {
        _errors.Clear(e.FieldIdentifier);
        Context.NotifyValidationStateChanged();
    }
}
