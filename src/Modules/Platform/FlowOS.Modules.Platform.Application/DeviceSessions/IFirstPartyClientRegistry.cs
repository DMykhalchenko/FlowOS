// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.DeviceSessions;

// ADR-0032 §1-2: the clients FlowOS itself registers (one per platform build), each with the exact redirect addresses it may be sent back to.
// Nothing is registered by default, so the grant is off until a client is configured.
public interface IFirstPartyClientRegistry
{
    /// <summary>True only for a registered client and one of ITS redirect addresses, compared exactly.</summary>
    bool IsRegistered(string clientId, string redirectUri);

    /// <summary>True for a registered client, whatever the address — the client of a token or revoke call.</summary>
    bool IsClient(string clientId);
}
