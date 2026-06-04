using FlowOS.Tools.GitHub.LocalRules.Models;

namespace FlowOS.Tools.GitHub.Defaults;

public static class FlowOSProjectFieldDefaults
{
    public static FlowOSProjectFieldMap Build() => new()
    {
        ProjectTitle = "FlowOS Roadmap",
        Fields =
        [
            new() { Name = "Status",           FieldType = "SingleSelect", Required = false, AllowedValues = ["Backlog", "Ready", "In Progress", "In Review", "Blocked", "Done"] },
            new() { Name = "Priority",         FieldType = "SingleSelect", Required = false, AllowedValues = ["P0", "P1", "P2", "P3"] },
            new() { Name = "Size",             FieldType = "SingleSelect", Required = false, AllowedValues = ["XS", "S", "M", "L", "XL"] },
            new() { Name = "Domain",           FieldType = "SingleSelect", Required = false, AllowedValues = ["Platform", "CRM", "Scheduling", "Booking", "Attendance", "Memberships", "Payments", "Notifications", "Gamification", "Shop", "Analytics", "Auth", "UI", "Integrations", "Architecture", "Documentation", "Quality", "Security", "Telegram", "Project-management"] },
            new() { Name = "Risk",             FieldType = "SingleSelect", Required = false, AllowedValues = ["Low", "Medium", "High"] },
            new() { Name = "Work Type",        FieldType = "SingleSelect", Required = false, AllowedValues = ["Feature", "Task", "Bug", "Chore", "Epic"] },
            new() { Name = "Target Milestone", FieldType = "Text",         Required = false, AllowedValues = [] },
            new() { Name = "Readiness",        FieldType = "SingleSelect", Required = false, AllowedValues = ["Ready", "Blocked", "Needs Info", "Needs Refinement", "Triage", "Draft"] },
            new() { Name = "Owner Role",       FieldType = "SingleSelect", Required = false, AllowedValues = ["Architect", "Platform Engineer", "Domain Engineer", "QA/Test Engineer", "Technical Writer", "Delivery Owner", "Reviewer"] },
            new() { Name = "Team",             FieldType = "SingleSelect", Required = false, AllowedValues = ["Platform", "Product", "Quality", "Documentation", "Governance"] },
            new() { Name = "Trace IDs",        FieldType = "Text",         Required = false, AllowedValues = [] },
        ],
    };
}
