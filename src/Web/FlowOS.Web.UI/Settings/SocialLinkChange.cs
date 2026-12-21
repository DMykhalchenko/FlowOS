// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;

namespace FlowOS.Web.Settings;

// One already-validated edit raised by SocialLinks: a canonical URL to set or replace, or null to clear.
public sealed record SocialLinkChange(SocialNetwork Network, string? Url);
