// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.Zoom;

// Persisted as a string. Revoked = Zoom refused our token (the person removed the app or the refresh failed):
// the tokens are gone and the person has to connect again; nothing is retried behind their back.
public enum ZoomConnectionStatus
{
    Connected,
    Disconnected,
    Revoked,
}
