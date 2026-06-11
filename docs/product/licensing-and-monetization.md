# Licensing and Monetization

Trace ID: TRC-PRODUCT-LICENSING-001


## Purpose

Define a long-term commercial strategy for FlowOS that supports community adoption, self-hosting, SaaS evolution, and sustainable business growth.

---

## Goals

FlowOS monetization and licensing model must:
- allow community adoption
- support self-hosting
- support future SaaS offerings
- support commercial sustainability
- avoid vendor lock-in
- support future enterprise customers
- avoid overcomplicating MVP

---

## 1. Licensing Strategy

### MIT

Advantages:
- maximal adoption and low legal friction
- easy for integrators and agencies

Disadvantages:
- weak protection against commercial repackaging
- hard to protect monetization moat

SaaS implications:
- anyone can host competing SaaS fork

Community implications:
- high contribution potential, high fork freedom

Commercial implications:
- monetization must rely on brand/services/speed

### Apache 2.0

Advantages:
- permissive like MIT + explicit patent grant
- better enterprise legal comfort

Disadvantages:
- still weak against hosted-fork competition

SaaS implications:
- same competitive exposure as MIT

Community implications:
- strong for external contributions and adoption

Commercial implications:
- monetization still mostly service-led

### GPLv3

Advantages:
- strong copyleft for distributed derivatives

Disadvantages:
- can reduce enterprise adoption
- legal complexity for integrations

SaaS implications:
- does not fully block SaaS competitors

Community implications:
- contributor base may narrow

Commercial implications:
- stronger control than permissive licenses, but friction is higher

### AGPL

Advantages:
- network copyleft closes SaaS loophole better than GPL

Disadvantages:
- many companies avoid AGPL dependencies
- high legal caution burden

SaaS implications:
- stronger deterrent against closed SaaS forks

Community implications:
- polarized adoption profile

Commercial implications:
- may push commercial license sales, but can slow ecosystem growth

### SSPL

Advantages:
- strong protection against cloud providers reselling hosted versions

Disadvantages:
- not OSI-approved; controversial
- major adoption friction

SaaS implications:
- very restrictive for hosted derivatives

Community implications:
- lower trust in open-source community segments

Commercial implications:
- protective but high ecosystem cost

### BSL

Advantages:
- source-available with monetization protection window
- can convert to open source after defined time

Disadvantages:
- not open source during restriction period
- licensing complexity must be managed carefully

SaaS implications:
- strong near-term commercial protection

Community implications:
- limits pure OSS contributor appeal

Commercial implications:
- good for early monetization moat

### Open Core (model, not single license)

Advantages:
- balances adoption and monetization
- clear free-to-paid upgrade path

Disadvantages:
- requires disciplined boundary between core and paid features
- can create community tension if boundaries feel unfair

SaaS implications:
- supports both self-hosted community and hosted premium strategy

Community implications:
- good if community core remains genuinely useful

Commercial implications:
- strongest practical path for small team sustainability

### Recommendation for FlowOS

Short-term recommendation:
- Open Core with permissive core license (Apache 2.0 preferred).
- Keep commercial extensions and hosted operations outside core.

Long-term recommendation:
- Continue Open Core + hosted SaaS + enterprise services.
- Reassess license only if competitive fork pressure materially threatens sustainability.

---

## 2. Recommended Product Model

### Options considered
- Fully open source
- Open core
- Source available
- Commercial only

### Recommended model
- Open Core.

### Why
- strong developer adoption via useful community edition
- practical monetization via premium capabilities and hosted operations
- supports SaaS and enterprise expansion without blocking self-hosters
- maintainable for small team if boundaries are explicit and documented

---

## 3. Product Editions

## Community
- Target audience: single studios, technical self-hosters, early adopters
- Deployment model: self-hosted
- Supported features: core operations baseline
- Limitations: limited advanced analytics/integrations/enterprise controls

## Studio
- Target audience: growing single-location businesses
- Deployment model: self-hosted or hosted
- Supported features: community + selected premium ops features
- Limitations: limited enterprise and franchise-scale controls

## Professional
- Target audience: multi-location operators with higher automation needs
- Deployment model: self-hosted or hosted
- Supported features: advanced analytics, automation depth, premium integrations
- Limitations: no full enterprise bespoke guarantees by default

## Enterprise
- Target audience: large organizations and regulated/high-compliance customers
- Deployment model: hosted dedicated or managed self-hosted
- Supported features: dedicated options, advanced support, SLA-grade operations
- Limitations: custom scope by contract

---

## 4. Community Edition (Self-Hosted)

Supported modules (baseline):
- CRM
- Scheduling
- Booking
- Memberships
- Attendance
- Website
- Notifications
- Basic Reporting

Limitations:
- reduced advanced analytics depth
- limited enterprise connectors
- no premium SLA/support guarantees
- limited advanced white-label and franchise controls

Upgrade path:
- Community -> Studio -> Professional -> Enterprise
- maintain data/model compatibility for non-disruptive upgrade

---

## 5. Commercial Features

Potential premium features:
- Multi-tenancy management tooling (beyond baseline readiness)
- White-labeling
- Custom Domains
- Advanced Analytics
- AI Assistant
- AI Automation
- Advanced Reporting
- Franchise Management
- Enterprise Integrations
- Priority Support

Distribution guidance:

Community:
- core modules
- essential notifications
- basic reporting

Professional:
- advanced analytics/reporting
- deeper automation and integrations
- white-label/custom domains (selected)

Enterprise:
- franchise management
- advanced/custom integrations
- priority support and enterprise operational features

---

## 6. SaaS Offering

Future hosted FlowOS should provide:
- guided onboarding
- automated tenant creation
- managed updates
- managed backups
- monitoring/alerting
- support workflows

### Self-hosted vs Hosted SaaS

Self-hosted advantages:
- control and deployment freedom
- data residency flexibility

Self-hosted disadvantages:
- operational burden on customer
- variable reliability/security maturity

Target customer:
- technical teams, agencies, cost-sensitive operators with infra capability

Hosted SaaS advantages:
- fastest time-to-value
- predictable updates, monitoring, backup, support

Hosted SaaS disadvantages:
- less infra control for customer
- recurring platform dependency

Target customer:
- operators focused on business outcomes over infrastructure management

---

## 7. Pricing Philosophy

No exact prices defined here.

Models considered:
- per user
- per instructor
- per location
- per booking volume
- per feature tier
- hybrid

Recommended philosophy:
- hybrid model: base plan by edition/feature tier + usage bands (bookings/notifications/storage) for fairness and scalability.

Why for yoga/wellness market:
- aligns cost with business size and activity
- reduces barrier for small studios
- scales naturally with growth

---

## 8. Tenant Plans (Conceptual)

## Trial
- Audience: evaluation customers
- Feature scope: time-limited subset with guided onboarding
- Operational expectation: easy conversion to paid plan

## Community
- Audience: self-hosted small studios
- Feature scope: baseline modules
- Operational expectation: self-managed infra/support

## Studio
- Audience: production single-studio operators
- Feature scope: baseline + selected premium productivity features
- Operational expectation: standard support

## Professional
- Audience: high-usage and multi-location operators
- Feature scope: advanced analytics/integrations/automation
- Operational expectation: stronger operational tooling and support

## Enterprise
- Audience: large/complex customers
- Feature scope: dedicated/compliance/customization options
- Operational expectation: SLA-driven support and governance

---

## 9. Feature Flags and Licensing

Use `Microsoft.FeatureManagement` for controlled availability.

Define:
- per-tenant feature activation
- beta feature cohorts
- plan-based availability
- staged rollout
- emergency kill switches

Examples:
- Shop
- Gamification
- AI Assistant
- Advanced Analytics
- White Label

Rule:
- flags support rollout and packaging, but do not replace authorization and contract governance.

---

## 10. Usage Metrics

Track early (even before billing):
- active clients
- bookings
- memberships
- payments
- orders
- storage usage
- automation runs
- notifications sent

Why now:
- capacity planning
- future pricing model validation
- feature adoption insights
- early anomaly detection

---

## 11. Billing Domain Boundaries

Must remain separate:

Client -> Studio payments:
- memberships
- classes
- merchandise

Studio -> FlowOS billing:
- subscription
- support
- enterprise services

Why separation is mandatory:
- different legal/accounting concerns
- different workflows and stakeholders
- cleaner domain boundaries and lower coupling risk

---

## 12. Enterprise Strategy

Future enterprise offerings may include:
- dedicated database option
- dedicated environment
- custom branding
- custom integrations
- SLA commitments
- support contracts
- training
- migration services

Roadmap note:
- define as commercial roadmap tracks, not MVP dependencies.

---

## 13. Open Source Governance

Practical model for small team:
- core team owns roadmap and release decisions
- contribution guidelines and review standards documented
- lightweight code ownership by domain/module
- issue triage cadence (weekly)
- CLA optional initially; re-evaluate before large-scale external contribution intake

Governance principles:
- transparent roadmap themes
- clear acceptance criteria for community PRs
- strict security/tenant boundary review for sensitive changes

---

## 14. Risks

### Fully Open Source
- community risk: strong adoption but fragmented priorities
- support burden: high unpaid demand
- fork risk: high
- sustainability risk: high without service moat
- legal complexity: low/moderate

### Open Core
- community risk: perceived unfairness if core too limited
- support burden: moderate
- fork risk: moderate
- sustainability risk: lower than fully OSS
- legal complexity: moderate

### Source Available
- community risk: lower OSS trust
- support burden: moderate
- fork risk: lower
- sustainability risk: moderate/low
- legal complexity: moderate/high

### Hosted SaaS
- community risk: perceived lock-in if self-host neglected
- support burden: high operational responsibility
- fork risk: reduced commercial risk if value in operations
- sustainability risk: healthier recurring revenue potential
- legal complexity: moderate

---

## 15. Final Recommendation

Recommended license (core):
- Apache 2.0 for community core.

Recommended product model:
- Open Core.

Recommended edition structure:
- Community / Studio / Professional / Enterprise.

Recommended SaaS strategy:
- Build hosted offering as operational premium path while preserving self-host viability.

Recommended monetization philosophy:
- hybrid tier + usage model with gradual plan sophistication.

This balances:
- long-term sustainability
- developer adoption
- SaaS expansion potential
- maintainability
- realistic execution for a small team

---

## 16. Practitioner-First Freemium Layer

*Added post-pivot. See TRC-VISION-001, TRC-TRUST-ECONOMY-001, TRC-CONSTITUTION-001.*

The editions above (§3) are studio-centric: they assume a tenant (studio) is the
primary paying customer. The practitioner-first pivot adds a parallel tier structure
whose primary actor is the individual practitioner — independent of any studio.

### The free tier is the trust-building layer

A practitioner can use FlowOS for free, indefinitely, without a studio relationship.
The free tier is not a trial. It is the foundation of the Довіра flywheel:

| Free (Practitioner Kernel) | What it provides |
|---|---|
| PractitionerProfile | Portable professional identity, platform-scoped |
| PublicPage | Bookable public page under the practitioner's brand |
| ClientBase | Full client list, owned by the practitioner |
| Довіра ledger | Acts recorded, reputation built, Щаблі earned |
| Basic scheduling | Session publication, availability windows |
| Basic notifications | Booking confirmations, reminders |

These tools are open-source (Apache 2.0) and free to use hosted or self-hosted.
This is a constitutional commitment (TRC-CONSTITUTION-001 §II.5) — the kernel
will never be made proprietary or paywalled.

### The paid tier is the organisational collaboration layer

Money enters when a practitioner wants to collaborate with studios at scale,
or when a studio wants to attract and manage multiple practitioners:

| Paid features | Who pays | Why |
|---|---|---|
| StudioCollaboration tools | Studio (tenant plan, §3) | Managing multiple practitioners, schedules, spaces |
| Multi-practitioner scheduling | Studio | Coordination across practitioners and rooms |
| Advanced analytics | Studio or Practitioner | Business insights beyond personal practice |
| White-label / custom domain | Studio | Brand separation from FlowOS |
| Priority support | Either | SLA-grade response |

A practitioner who works independently — with their own clients, outside any
studio relationship — never needs to pay. Their value is in their Довіра, not in
their subscription.

### The flywheel

```
Practitioner joins free
    → builds Довіра through acts (free tools)
    → attracts students → attracts studio collaboration requests
    → studio activates paid plan to manage collaboration
    → practitioner may optionally upgrade for advanced personal tooling
    → high-Довіра practitioners attract high-Довіра studios
    → self-reinforcing loop
```

The practitioner's free tier is the engine that drives studio revenue.
Studios pay because high-trust practitioners chose to work with them —
and those practitioners chose FlowOS because it never extracted from them.

### Revenue model constraint (constitutional)

FlowOS earns a flat fee for organisational tooling. It never earns a percentage
of practitioner revenue. It never sells trust signals. It never charges for
Довіра accumulation. These are Article II commitments in TRC-CONSTITUTION-001.

See `product/product-constitution.md` for the full set of unconditional constraints
that govern all future monetisation decisions.
