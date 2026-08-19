// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Messenger.Application.Ports;

public enum MessengerSendFailureReason
{
    TemplateNotApproved,
    OutsideWindow,
    PageNotConnected,
    ProviderError,
}

public sealed record MessengerSendResult(bool Success, string? ProviderMessageId, MessengerSendFailureReason? FailureReason)
{
    public static MessengerSendResult Sent(string providerMessageId) => new(true, providerMessageId, null);

    public static MessengerSendResult Failed(MessengerSendFailureReason reason) => new(false, null, reason);
}
