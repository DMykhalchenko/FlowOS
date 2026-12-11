// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;

public enum ConnectionCheckOutcome
{
    /// <summary>The service answered and accepted the key.</summary>
    Ok,

    /// <summary>This stand holds no key for the service, so nothing was asked.</summary>
    NotConfigured,

    /// <summary>The service answered and refused the key (HTTP 401/403).</summary>
    Refused,

    /// <summary>The service answered, but with a problem (another HTTP status, an error code, a webhook that is not where it should be).</summary>
    Failing,

    /// <summary>No answer: a transport error or a timeout.</summary>
    Unreachable,
}
