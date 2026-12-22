// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.DeviceSessions;

// ADR-0032 §1-2: configuration section "FirstPartyAuth". Nothing is registered by default, so the grant stays off until the host lists a client.
public sealed class FirstPartyClientsOptions
{
    public const string SectionName = "FirstPartyAuth";

    public List<FirstPartyClientOptions> Clients { get; set; } = [];
}
