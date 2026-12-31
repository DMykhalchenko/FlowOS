// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

/// <summary>What «Профіль і вхід» shows and changes. An unset name or city is empty.</summary>
public sealed record MyProfile(string Name, string City, string Initial, string? PhotoSrc);
