using FlowOS.Tools.GitHub.LocalRules.Models;

namespace FlowOS.Tools.GitHub.Defaults;

public static class FlowOSMilestoneDefaults
{
    public static FlowOSMilestoneRoadmap Build() => new()
    {
        Milestones =
        [
            new() { Title = "M0 - Foundation & Pre-MVP Setup",   Description = "Foundation and pre-MVP setup.",                                                                                          DueDate = "2026-06-30" },
            new() { Title = "M1 - Core Operations MVP",          Description = "Core operations MVP: CRM basics, schedule/classes, booking, attendance, notifications.",                                 DueDate = "2026-08-31" },
            new() { Title = "M2 - Payments & Memberships",       Description = "Memberships lifecycle, LiqPay checkout, payment audit and failure handling, internal credits.",                          DueDate = "2026-10-31" },
            new() { Title = "M3 - Engagement, Shop, Analytics",  Description = "Gamification baseline, mini shop, analytics dashboards v1, SEO/GEO public site readiness.",                             DueDate = "2026-12-15" },
            new() { Title = "M4 - SaaS Hardening",               Description = "Tenant admin hardening, observability, security and GDPR readiness, performance improvements.",                         DueDate = "2027-02-28" },
            new() { Title = "M5 - Practitioner Platform",        Description = "Practitioner-first domain implementation: PractitionerProfile, TrustLedger (Довіра), StudioCollaboration, PractitionerPublicPage. Based on TRC-PRACTITIONER-FIRST-001.", DueDate = "2027-05-31" },
            new() { Title = "M6 - Довіра Foundation",            Description = "Trust ledger core (GAP-1/2): TrustLedger aggregate, immutable append-only ledger, derived balance (DEC-017), neutral M=1.0 delta engine (DEC-027), versioned weight config. Gated by market-thesis validation (Gate G0). TRC-TRUST-HARDENING-MILESTONES-001." },
            new() { Title = "M7 - Acts & Proof of Participation", Description = "Shared-act occurrence proof (GAP-3) + act taxonomy (Epic #452) + Teacher↔Student relationship (RES-009): slot-as-contract, IPresenceProof (mutual confirmation), role-in-act rule, group class, per-role ledger projection, platform-scoped relationship graph. TRC-TRUST-HARDENING-MILESTONES-001." },
            new() { Title = "M8 - Open Core & Legal Contour",    Description = "Kernel/Pro boundary (GAP-6): pro/ directory + LICENSE, kernel-standalone architecture test, constitutional CLA (lawyer-drafted), civic-org entity prep. Parallel to M6/M7; gates first external contribution. TRC-TRUST-HARDENING-MILESTONES-001." },
            new() { Title = "M9 - Governance Transfer",          Description = "Deferred founder→community transfer: replacement non-seniority maturity trigger (no Щаблі), civic-org legal entity, constitution-governance amendment via quorum. Gated on M8 entity + validated thesis. TRC-TRUST-HARDENING-MILESTONES-001." },
        ],
    };
}
