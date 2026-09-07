// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

/// <summary>
/// The natural person executing a signature, captured at request time rather than assumed from the
/// account holder (#4507). <see cref="TaxIdentifier"/> is optional — it distinguishes an authorised
/// representative's own ІПН/ЄДРПОУ from the studio's, when the studio is a ТОВ.
/// </summary>
public readonly record struct SigningIdentity(string FullName, SignerRole Role, string? TaxIdentifier);
