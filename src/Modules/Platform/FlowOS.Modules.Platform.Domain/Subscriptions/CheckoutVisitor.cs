// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

/// <summary>#12756 — the analytics identity of a buyer who accepted analytics cookies, kept from the checkout until it is paid.</summary>
public readonly record struct CheckoutVisitor(string ClientId, string? SessionId, bool AdConsent)
{
    public const int MaxIdLength = 64;
}
