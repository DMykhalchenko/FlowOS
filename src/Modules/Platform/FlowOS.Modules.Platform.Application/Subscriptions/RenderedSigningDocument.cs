// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Subscriptions;

/// <summary>
/// The bytes <see cref="ISigningDocumentRenderer"/> produced, plus their SHA-256 (lowercase hex) so the
/// caller can pin exactly what was rendered before it is stored (#6035) — the pin a later signature
/// verification must match, not a hash recomputed after the fact from whatever the store returns.
/// </summary>
public sealed record RenderedSigningDocument(byte[] Content, string Sha256Hex);
