// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Pages.Practitioner;

// #7359 (D48-A4) — an own condition of the premises: a name the space typed itself, in one of the catalogue's groups or none («Інше»). It has no key,
// no search and no translation; the wizard keeps it until «Створити».
public sealed record PremisesOwnCondition(string Text, string? Group);
