// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.ContentHub;
using FlowOS.Web.LearningPaths;

namespace FlowOS.Web.Scheduling;

// #12499 — what the prerender of /s/{slug} read, kept for the circuit of the same page load (PrerenderHandoff). One entry per load, never per slug: two visitors who open a
// studio at once each take their own, so neither circuit swaps the page on screen for «Завантаження…» (CLS 1.5 on production with a slug-keyed entry).
public sealed record StudioHomeSnapshot(StudioPublicHome? Home, PublicSpaceStatus? Off, IReadOnlyList<StudioContentPageLink> Pages, IReadOnlyList<PublicPlanView> Plans);
