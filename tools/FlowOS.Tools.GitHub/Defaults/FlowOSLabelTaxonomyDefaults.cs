using FlowOS.Tools.GitHub.LocalRules.Models;

namespace FlowOS.Tools.GitHub.Defaults;

public static class FlowOSLabelTaxonomyDefaults
{
    public static FlowOSLabelTaxonomy Build() => new()
    {
        Labels =
        [
            new() { Category = "type", Name = "type:epic",    Color = "ededed", Description = "Epic issue spanning multiple features." },
            new() { Category = "type", Name = "type:feature", Color = "ededed", Description = "Feature or user story." },
            new() { Category = "type", Name = "type:task",    Color = "ededed", Description = "Implementation task." },
            new() { Category = "type", Name = "type:bug",     Color = "d73a4a", Description = "Bug or defect." },
            new() { Category = "type", Name = "type:chore",   Color = "ededed", Description = "Chore, maintenance, or tooling." },

            new() { Category = "priority", Name = "priority:P0", Color = "b60205", Description = "Critical — blocks release." },
            new() { Category = "priority", Name = "priority:P1", Color = "e11d48", Description = "High — must complete this milestone." },
            new() { Category = "priority", Name = "priority:P2", Color = "f97316", Description = "Medium — complete if capacity allows." },
            new() { Category = "priority", Name = "priority:P3", Color = "fbbf24", Description = "Low — nice to have." },

            new() { Category = "severity", Name = "severity:S1", Color = "b60205", Description = "Critical — data loss or security breach." },
            new() { Category = "severity", Name = "severity:S2", Color = "e11d48", Description = "High — major feature broken." },
            new() { Category = "severity", Name = "severity:S3", Color = "f97316", Description = "Medium — partial functionality broken." },
            new() { Category = "severity", Name = "severity:S4", Color = "fbbf24", Description = "Low — minor or cosmetic issue." },

            new() { Category = "status", Name = "status:blocked",    Color = "b60205", Description = "Blocked by external dependency." },
            new() { Category = "status", Name = "status:needs-info", Color = "5319e7", Description = "Needs clarification before progress." },

            new() { Category = "domain", Name = "domain:platform",       Color = "ededed", Description = "Platform/infrastructure domain." },
            new() { Category = "domain", Name = "domain:crm",            Color = "ededed", Description = "CRM domain." },
            new() { Category = "domain", Name = "domain:scheduling",     Color = "ededed", Description = "Scheduling domain." },
            new() { Category = "domain", Name = "domain:booking",        Color = "ededed", Description = "Booking domain." },
            new() { Category = "domain", Name = "domain:attendance",     Color = "ededed", Description = "Attendance domain." },
            new() { Category = "domain", Name = "domain:memberships",    Color = "ededed", Description = "Memberships domain." },
            new() { Category = "domain", Name = "domain:payments",       Color = "ededed", Description = "Payments domain." },
            new() { Category = "domain", Name = "domain:notifications",  Color = "ededed", Description = "Notifications domain." },
            new() { Category = "domain", Name = "domain:gamification",   Color = "ededed", Description = "Gamification domain." },
            new() { Category = "domain", Name = "domain:shop",           Color = "ededed", Description = "Shop domain." },
            new() { Category = "domain", Name = "domain:analytics",      Color = "ededed", Description = "Analytics domain." },
            new() { Category = "domain", Name = "domain:auth",           Color = "ededed", Description = "Auth domain." },
            new() { Category = "domain", Name = "domain:ui",             Color = "ededed", Description = "UI/frontend domain." },
            new() { Category = "domain", Name = "domain:integrations",   Color = "ededed", Description = "External integrations domain." },
            new() { Category = "domain", Name = "domain:architecture",   Color = "ededed", Description = "Architecture governance." },
            new() { Category = "domain", Name = "domain:documentation",  Color = "ededed", Description = "Documentation domain." },
            new() { Category = "domain", Name = "domain:quality",        Color = "ededed", Description = "Quality and testing domain." },
            new() { Category = "domain", Name = "domain:security",       Color = "ededed", Description = "Security domain." },
            new() { Category = "domain", Name = "domain:telegram",       Color = "ededed", Description = "Telegram integration domain." },
            new() { Category = "domain", Name = "domain:telegram-bot",   Color = "ededed", Description = "Telegram Bot adapter sub-domain." },
            new() { Category = "domain", Name = "domain:telegram-miniapp", Color = "ededed", Description = "Telegram Mini App sub-domain." },
            new() { Category = "domain", Name = "domain:practitioner",  Color = "0ea5e9", Description = "Practitioner domain: PractitionerProfile, PublicPage, StudioCollaboration." },
            new() { Category = "domain", Name = "domain:trust",         Color = "8b5cf6", Description = "Trust economy domain: TrustLedger, Довіра acts, Щаблі milestones." },

            new() { Category = "risk", Name = "risk:tenant-isolation", Color = "b60205", Description = "Risk: cross-tenant data leakage or isolation breach." },
            new() { Category = "risk", Name = "risk:security",         Color = "b60205", Description = "Risk: security or authentication concern." },

            new() { Category = "cross-cutting", Name = "tenant",           Color = "ededed", Description = "Multi-tenant impact." },
            new() { Category = "cross-cutting", Name = "security",         Color = "b60205", Description = "Security impact." },
            new() { Category = "cross-cutting", Name = "gdpr",             Color = "ededed", Description = "GDPR/privacy impact." },
            new() { Category = "cross-cutting", Name = "audit",            Color = "ededed", Description = "Audit trail or compliance." },
            new() { Category = "cross-cutting", Name = "tech-debt",        Color = "ededed", Description = "Technical debt." },
            new() { Category = "cross-cutting", Name = "good-first-issue", Color = "7057ff", Description = "Good for newcomers." },
            new() { Category = "cross-cutting", Name = "needs-decision",   Color = "0075ca", Description = "Requires architectural or process decision." },

            new() { Category = "size", Name = "size:XS", Color = "ededed", Description = "Extra small — less than 2 hours." },
            new() { Category = "size", Name = "size:S",  Color = "ededed", Description = "Small — less than 1 day." },
            new() { Category = "size", Name = "size:M",  Color = "ededed", Description = "Medium — 1 to 3 days." },
            new() { Category = "size", Name = "size:L",  Color = "ededed", Description = "Large — 3 to 5 days." },
            new() { Category = "size", Name = "size:XL", Color = "ededed", Description = "Extra large — more than 5 days." },
        ],
    };
}
