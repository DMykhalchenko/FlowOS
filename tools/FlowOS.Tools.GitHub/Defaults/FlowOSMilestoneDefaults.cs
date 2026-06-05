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
        ],
    };
}
