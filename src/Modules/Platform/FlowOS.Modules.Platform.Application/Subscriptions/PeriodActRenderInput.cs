// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

/// <summary>
/// Everything <see cref="ISigningDocumentRenderer.RenderPeriodActAsync"/> needs to build the Акт
/// приймання-передачі for one confirmed invoice (#6035) — data Platform already owns, so unlike
/// <see cref="LicenceContractRenderInput"/> this crosses no module boundary.
/// </summary>
public sealed record PeriodActRenderInput(
    string InvoiceReference,
    long AmountKopecks,
    BillingPeriod Period,
    DateTimeOffset IssuedAt,
    string SubjectDisplayName,
    SigningIdentity Signer);
