// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Integrations;

/// <summary>A visitor of an ad who sent a form while the switch was on: for whom, under which random key, and what Meta needs to recognise its own click.</summary>
public sealed record AdVisitor(string RecipientKey, Guid Key, string ClickId, string? UserAgent);
