// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Messenger.Application.Ports;

public enum MessengerSendFailureReason
{
    TemplateNotApproved,
    OutsideWindow,
    PageNotConnected,
    ProviderError,

    // The PSID itself is dead — the person blocked the Page, or the account is gone (#7121). A fact about the
    // RECIPIENT, so unlike ProviderError it says nothing about the Page's token and never degrades it, and
    // unlike a rate limit retrying cannot help.
    RecipientUnreachable,
}

public sealed record MessengerSendResult(
    bool Success, string? ProviderMessageId, MessengerSendFailureReason? FailureReason, string? ProviderErrorCode = null,
    MessengerProviderErrorDetail? ProviderErrorDetail = null)
{
    public static MessengerSendResult Sent(string providerMessageId) => new(true, providerMessageId, null);

    // ProviderErrorCode carries the adapter's own classification of a ProviderError (e.g. "meta_401") so
    // the caller can record it as MessengerPageConnection.DegradeReason (#5024) — null for every other
    // failure reason, which is a precondition failure rather than a connection-health signal.
    public static MessengerSendResult Failed(
        MessengerSendFailureReason reason, string? providerErrorCode = null, MessengerProviderErrorDetail? providerErrorDetail = null) =>
        new(false, null, reason, providerErrorCode, providerErrorDetail);
}
