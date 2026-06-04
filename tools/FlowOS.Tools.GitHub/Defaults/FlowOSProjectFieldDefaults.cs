using FlowOS.Tools.GitHub.LocalRules.Models;

namespace FlowOS.Tools.GitHub.Defaults;

public static class FlowOSProjectFieldDefaults
{
    // GitHub Projects V2 node IDs for the FlowOS Roadmap project (PVT_kwHOARWNhc4BZKQ8).
    // Field and option IDs are stable for the lifetime of the project; they change only if
    // the project is deleted and recreated, or a field/option is removed and re-added.
    // When these IDs are present, detect and apply skip the corresponding API resolution calls.
    public static FlowOSProjectFieldMap Build() => new()
    {
        ProjectTitle = "FlowOS Roadmap",
        ProjectNodeId = "PVT_kwHOARWNhc4BZKQ8",
        Fields =
        [
            new()
            {
                Name = "Status", FieldType = "SingleSelect", Required = false,
                AllowedValues = ["Backlog", "Ready", "In Progress", "In Review", "Blocked", "Done"],
                FieldNodeId = "PVTSSF_lAHOARWNhc4BZKQ8zhUK8gk",
                OptionNodeIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Backlog"]     = "f75ad846",
                    ["Ready"]       = "bb509c2d",
                    ["In Progress"] = "47fc9ee4",
                    ["In Review"]   = "46394ac2",
                    ["Blocked"]     = "7f69d4d3",
                    ["Done"]        = "98236657",
                },
            },
            new()
            {
                Name = "Priority", FieldType = "SingleSelect", Required = false,
                AllowedValues = ["P0", "P1", "P2", "P3"],
                FieldNodeId = "PVTSSF_lAHOARWNhc4BZKQ8zhULA74",
                OptionNodeIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["P0"] = "e675f098",
                    ["P1"] = "d59b3c73",
                    ["P2"] = "0accfed3",
                    ["P3"] = "8f890ea6",
                },
            },
            new()
            {
                Name = "Size", FieldType = "SingleSelect", Required = false,
                AllowedValues = ["XS", "S", "M", "L", "XL"],
                FieldNodeId = "PVTSSF_lAHOARWNhc4BZKQ8zhULA80",
                OptionNodeIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["XS"] = "079de4a0",
                    ["S"]  = "b5b71569",
                    ["M"]  = "3d11173c",
                    ["L"]  = "f142abb7",
                    ["XL"] = "49251df4",
                },
            },
            new()
            {
                Name = "Domain", FieldType = "SingleSelect", Required = false,
                AllowedValues = ["Platform", "CRM", "Scheduling", "Booking", "Attendance", "Memberships", "Payments", "Notifications", "Gamification", "Shop", "Analytics", "Auth", "UI", "Integrations", "Architecture", "Documentation", "Quality", "Security", "Telegram", "Project-management"],
                FieldNodeId = "PVTSSF_lAHOARWNhc4BZKQ8zhULA88",
                OptionNodeIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["platform"]          = "2ec37d9c",
                    ["crm"]               = "5b3fbd14",
                    ["scheduling"]        = "40912133",
                    ["booking"]           = "70839f9b",
                    ["attendance"]        = "7f49e5cc",
                    ["memberships"]       = "b2f567c7",
                    ["payments"]          = "83a4742b",
                    ["notifications"]     = "7d89d3d6",
                    ["gamification"]      = "637d41b8",
                    ["shop"]              = "e43b7095",
                    ["analytics"]         = "98dd128b",
                    ["auth"]              = "65536852",
                    ["ui"]                = "0b0c1370",
                    ["integrations"]      = "3452c8da",
                    ["Architecture"]      = "b50e3839",
                    ["Documentation"]     = "2f43bff1",
                    ["Quality"]           = "db579cb3",
                    ["Security"]          = "bd4ed1c9",
                    ["Project-management"] = "302ea01c",
                    ["Telegram"]          = "eccdf4ab",
                    ["Triage"]            = "feed51f8",
                },
            },
            new()
            {
                Name = "Risk", FieldType = "SingleSelect", Required = false,
                AllowedValues = ["Low", "Medium", "High"],
                FieldNodeId = "PVTSSF_lAHOARWNhc4BZKQ8zhULBAc",
                OptionNodeIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Low"]    = "b0662770",
                    ["Medium"] = "54a3b7e2",
                    ["High"]   = "33d57710",
                },
            },
            new()
            {
                Name = "Work Type", FieldType = "SingleSelect", Required = false,
                AllowedValues = ["Feature", "Task", "Bug", "Chore", "Epic"],
                FieldNodeId = "PVTSSF_lAHOARWNhc4BZKQ8zhUNwl4",
                OptionNodeIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Epic"]    = "34a5139e",
                    ["Feature"] = "ef830b24",
                    ["Task"]    = "e085cfba",
                    ["Bug"]     = "6382ee16",
                    ["Chore"]   = "29c65411",
                },
            },
            new() { Name = "Target Milestone", FieldType = "Text", Required = false, AllowedValues = [], FieldNodeId = "PVTF_lAHOARWNhc4BZKQ8zhULA90" },
            new()
            {
                Name = "Readiness", FieldType = "SingleSelect", Required = false,
                AllowedValues = ["Ready", "Blocked", "Needs Info", "Needs Refinement", "Triage", "Draft"],
                FieldNodeId = "PVTSSF_lAHOARWNhc4BZKQ8zhUNwpU",
                OptionNodeIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Draft"]             = "42ff522e",
                    ["Needs Info"]        = "a0d4eb75",
                    ["Ready"]             = "3afffea9",
                    ["Blocked"]           = "18ce3be2",
                    ["Needs Refinement"]  = "b05f5f64",
                    ["Triage"]            = "ee15bdcc",
                },
            },
            new()
            {
                Name = "Owner Role", FieldType = "SingleSelect", Required = false,
                AllowedValues = ["Architect", "Platform Engineer", "Domain Engineer", "QA/Test Engineer", "Technical Writer", "Delivery Owner", "Reviewer"],
                FieldNodeId = "PVTSSF_lAHOARWNhc4BZKQ8zhUNwqM",
                OptionNodeIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Delivery Owner"]    = "c20fc90d",
                    ["Reviewer"]          = "52dd6039",
                    ["Architect"]         = "ee948834",
                    ["Platform Engineer"] = "221f471c",
                    ["Domain Engineer"]   = "78147a5e",
                    ["QA/Test Engineer"]  = "57dc770b",
                    ["Technical Writer"]  = "52f4ec37",
                },
            },
            new()
            {
                Name = "Team", FieldType = "SingleSelect", Required = false,
                AllowedValues = ["Platform", "Product", "Quality", "Documentation", "Governance"],
                FieldNodeId = "PVTSSF_lAHOARWNhc4BZKQ8zhUK8vg",
                OptionNodeIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Platform"]      = "a86f227d",
                    ["Product"]       = "96af90c0",
                    ["Quality"]       = "44c92886",
                    ["Documentation"] = "47de6d3a",
                    ["Governance"]    = "dc4aaa58",
                },
            },
            new() { Name = "Trace IDs", FieldType = "Text", Required = false, AllowedValues = [], FieldNodeId = "PVTF_lAHOARWNhc4BZKQ8zhUNwoY" },
        ],
    };
}
