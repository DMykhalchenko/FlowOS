# GitHub Project Views and Charts — FlowOS Roadmap

Configuration reference for the **FlowOS Roadmap** GitHub Project.  
All views and charts must be created manually in the GitHub Projects UI — the GitHub API does not expose view or chart creation endpoints.

## Project Fields Available

All views below rely only on fields defined in `tools/FlowOS.Tools.GitHub/Defaults/ProjectFieldDefaults.cs` (canonical, tool-embedded) plus GitHub built-in fields.

| Field | Type | Source |
|-------|------|--------|
| Status | Single-select (built-in) | GitHub Projects |
| Priority | Single-select | `ProjectFieldDefaults.cs` |
| Size | Single-select | `ProjectFieldDefaults.cs` |
| Domain | Single-select | `ProjectFieldDefaults.cs` |
| Risk | Single-select | `ProjectFieldDefaults.cs` |
| Work Type | Single-select | `ProjectFieldDefaults.cs` |
| Target Milestone | Text | `ProjectFieldDefaults.cs` |
| Readiness | Single-select | `ProjectFieldDefaults.cs` |
| Owner Role | Single-select | `ProjectFieldDefaults.cs` |
| Team | Single-select | `ProjectFieldDefaults.cs` |
| Trace IDs | Text | `ProjectFieldDefaults.cs` |
| Iteration | Iteration (built-in) | GitHub Projects |
| Milestone | Milestone (built-in) | GitHub Projects |

### Missing fields

No new project fields are required for any view or chart below. The **Work by Epic** chart relies on the GitHub sub-issue parent relation rather than a dedicated project field; this relationship is not directly queryable in GitHub chart UI, so that chart is approximated by grouping on `Work Type = Epic` children via Domain or Team instead.

---

## Views

### 1. Roadmap by Target Milestone

**Purpose:** Top-level roadmap review across all milestones. Answers "what is planned for each release."

| Setting | Value |
|---------|-------|
| Layout | Board |
| Group by | Target Milestone |
| Sort | Priority (P0 → P3) |
| Filter | State: Open |
| Audience | Delivery owner, architecture review |

### 2. Backlog by Priority

**Purpose:** Prioritization review. Surfaces what is highest priority across the entire open backlog.

| Setting | Value |
|---------|-------|
| Layout | Table |
| Group by | Priority |
| Sort | Updated (descending) |
| Filter | State: Open |
| Audience | Delivery owner, domain engineers |

### 3. Ready for Planning

**Purpose:** Identifies issues fully refined and ready to pick up in the next iteration.

| Setting | Value |
|---------|-------|
| Layout | Table |
| Group by | Domain |
| Sort | Priority (P0 → P3) |
| Filter | State: Open, Readiness: Ready |
| Audience | Planning session, team leads |

### 4. Foundation Work

**Purpose:** Isolates platform, architecture, and quality infrastructure work.

| Setting | Value |
|---------|-------|
| Layout | Board |
| Group by | Status |
| Sort | Priority |
| Filter | State: Open, Domain: Platform OR Architecture OR Quality |
| Audience | Platform engineer, architect |

### 5. UX and Design Work

**Purpose:** Tracks all user interface and design tasks separately from backend work.

| Setting | Value |
|---------|-------|
| Layout | Board |
| Group by | Status |
| Sort | Priority |
| Filter | State: Open, Domain: UI |
| Audience | UX lead, domain engineers |

### 6. Growth and Integrations Work

**Purpose:** Tracks growth-focused and third-party integration work.

| Setting | Value |
|---------|-------|
| Layout | Table |
| Group by | Domain |
| Sort | Priority |
| Filter | State: Open, Domain: Integrations OR Shop OR Analytics |
| Audience | Product, delivery owner |

### 7. Backend Capability Architecture Work

**Purpose:** Dedicated view for cross-cutting backend capability and architectural decisions.

| Setting | Value |
|---------|-------|
| Layout | Table |
| Group by | Work Type |
| Sort | Priority |
| Filter | State: Open, Domain: Architecture |
| Audience | Architect, platform engineer |

### 8. Booking and Scheduling Work

**Purpose:** Focused delivery view for the core scheduling and booking vertical slice.

| Setting | Value |
|---------|-------|
| Layout | Board |
| Group by | Status |
| Sort | Priority |
| Filter | State: Open, Domain: Booking OR Scheduling |
| Audience | Domain engineers, delivery owner |

### 9. Blocked Work

**Purpose:** Immediate visibility into everything that cannot progress. Daily standup input.

| Setting | Value |
|---------|-------|
| Layout | Table |
| Group by | Domain |
| Sort | Priority |
| Filter | State: Open, Readiness: Blocked |
| Audience | Delivery owner, whole team |

### 10. High Risk Work

**Purpose:** Risk management review. Flags issues that carry architectural or delivery risk.

| Setting | Value |
|---------|-------|
| Layout | Table |
| Group by | Domain |
| Sort | Priority |
| Filter | State: Open, Risk: High |
| Audience | Architect, delivery owner |

### 11. Documentation-First Work

**Purpose:** Surfaces all documentation tasks for progress tracking and sign-off.

| Setting | Value |
|---------|-------|
| Layout | Table |
| Group by | Status |
| Sort | Updated (descending) |
| Filter | State: Open, Domain: Documentation |
| Audience | Technical writer, delivery owner |

### 12. Recently Updated

**Purpose:** Quick catch-up view after absence. Shows what moved recently across the whole project.

| Setting | Value |
|---------|-------|
| Layout | Table |
| Group by | — (no grouping) |
| Sort | Updated (descending) |
| Filter | State: Open |
| Audience | Anyone returning from leave or context switch |

---

## Charts (Insights)

GitHub Projects Insights are bar or column charts. All charts below use the built-in Insights feature (Project → Insights tab → New chart).

### 1. Issue Count by Status

**Purpose:** Snapshot of work distribution across execution states. Core health indicator.

| Setting | Value |
|---------|-------|
| Chart type | Bar |
| X-axis | Status |
| Group by | — |
| Filter | State: Open |
| Interpretation | Large Backlog or Blocked bars require action. In Progress should stay bounded to team capacity. |

### 2. Issue Count by Priority

**Purpose:** Validates that high-priority work stays small and actively progresses.

| Setting | Value |
|---------|-------|
| Chart type | Bar |
| X-axis | Priority |
| Group by | — |
| Filter | State: Open |
| Interpretation | P0 and P1 columns should be small. A large P0 bar is an escalation signal. |

### 3. Issue Count by Domain

**Purpose:** Identifies which domains are carrying the most open work.

| Setting | Value |
|---------|-------|
| Chart type | Bar |
| X-axis | Domain |
| Group by | — |
| Filter | State: Open |
| Interpretation | Imbalanced domain spread may indicate under-resourced areas or scope creep. |

### 4. Issue Count by Work Type

**Purpose:** Reveals the ratio of features, tasks, bugs, chores, and epics in the open backlog.

| Setting | Value |
|---------|-------|
| Chart type | Bar |
| X-axis | Work Type |
| Group by | — |
| Filter | State: Open |
| Interpretation | A high Bug count is a quality signal. High Chore count may indicate tech-debt pressure. |

### 5. Issue Count by Target Milestone

**Purpose:** Shows how work is distributed across planned milestones. Validates milestone balance.

| Setting | Value |
|---------|-------|
| Chart type | Bar |
| X-axis | Target Milestone |
| Group by | — |
| Filter | State: Open |
| Interpretation | Overloaded milestones require prioritization or deferral decisions. |

### 6. Open Work by Risk

**Purpose:** Monitors risk exposure in the active backlog.

| Setting | Value |
|---------|-------|
| Chart type | Bar |
| X-axis | Risk |
| Group by | — |
| Filter | State: Open |
| Interpretation | High risk items require active mitigation plans before entering implementation. |

### 7. Ready vs Not Ready

**Purpose:** Measures planning completeness. Reflects the team's ability to start work immediately.

| Setting | Value |
|---------|-------|
| Chart type | Bar |
| X-axis | Readiness |
| Group by | — |
| Filter | State: Open |
| Interpretation | A small Ready slice signals a planning bottleneck. A large Blocked slice needs immediate attention. |

### 8. Work by Domain and Priority

**Purpose:** Cross-cut of domain load and priority. Surfaces high-priority work hidden in under-reviewed domains.

| Setting | Value |
|---------|-------|
| Chart type | Stacked bar |
| X-axis | Domain |
| Group by | Priority |
| Filter | State: Open |
| Interpretation | Domains with stacked P0/P1 need resourcing attention regardless of total volume. |

### 9. Completed Work over Time

**Purpose:** Delivery throughput indicator. Confirms the team is closing issues not just opening them.

| Setting | Value |
|---------|-------|
| Chart type | Bar (historical) |
| X-axis | Closed date (by week or month) |
| Group by | Work Type |
| Filter | State: Closed |
| Interpretation | Flat or declining completions indicate velocity problems. Requires GitHub's historical Insights feature (beta). |

### 10. High-Priority Work by Domain

**Purpose:** Planning and resourcing view — shows where P0/P1 work is concentrated by domain.

| Setting | Value |
|---------|-------|
| Chart type | Bar |
| X-axis | Domain |
| Group by | Priority |
| Filter | State: Open, Priority: P0 OR P1 |
| Interpretation | Use this chart before each planning cycle to route engineer capacity to the right domains. |

---

## Setup Notes

- Charts 1–8 and 10 are available to any project admin via **Project → Insights → New chart** today.
- Chart 9 (completed over time) requires the GitHub Projects historical Insights feature which may be in beta for the account; check availability under Insights before creating it.
- Views must be saved via **Project → Views → New view** and then renamed after configuration.
- Filters on multi-value fields (e.g. `Domain: Booking OR Scheduling`) use the GitHub Projects filter syntax: `domain:Booking,Scheduling`.
- All views and charts are non-destructive — they do not mutate issue data.
