// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.PlatformServices;

/// <summary>How a value kept on the client is stored: a sealed HttpOnly cookie on the web, the device's secure storage in the shell.</summary>
public sealed record ClientCookieOptions(string Path, TimeSpan? MaxAge = null, bool Lax = true);
