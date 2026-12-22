// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.DeviceSessions;

public sealed class FirstPartyClientOptions
{
    public string ClientId { get; set; } = string.Empty;

    // https app links only (ADR-0032, answered 2026-12-22): compared exactly, never by prefix.
    public List<string> RedirectUris { get; set; } = [];
}
