// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

/// <summary>
/// #11962 — the measurement visitor of an online checkout, kept on the payment attempt only when the payer had granted analytics
/// consent, so the completed payment can be counted once from the server (an analytics conversion) for the session that brought
/// them. <see cref="ClientId"/> and <see cref="SessionId"/> are the analytics tool's own browser ids; <see cref="AdConsent"/> is
/// whether the payer also agreed to advertising use. Erased with the rest of the payer's data.
/// </summary>
public readonly record struct ConversionVisitor(string ClientId, string? SessionId, bool AdConsent);
