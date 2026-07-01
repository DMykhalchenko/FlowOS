# FlowOS SaaS Readiness Baseline

Trace ID: TRC-SAAS-001

## Purpose

This checklist ensures FlowOS can evolve from one studio to many studios without re-architecture.

## Current Stage

- product stage: active development (M5 — Practitioner Platform), staging deployed
- delivery mode: single-studio first
- architecture intent: SaaS-ready modular monolith

The checklist below defines the ongoing readiness bar, not a one-time pre-launch gate — treat items as living criteria, not milestone-dated facts.

## Tenant Isolation Checklist

- all tenant-owned entities include `TenantId`
- all tenant-owned queries are tenant-scoped by default
- platform-level queries are explicitly separated from tenant queries
- integration events include tenant context where required
- audit records include tenant context

## Identity and Access Checklist

- platform roles and studio roles are separated
- authorization policies are role-scope aware (platform vs studio)
- admin endpoints validate tenant scope
- support operations require explicit cross-tenant elevation path
- local registration/login flow is supported
- social registration/login flow is supported for selected providers
- external auth identities are mapped safely to tenant-aware user accounts

## Data and Persistence Checklist

- shared PostgreSQL database is used initially
- no database-per-tenant logic is introduced by default
- EF Core migrations are tenant-model aware
- unique indexes are reviewed for tenant-safe composition (for example `TenantId + NaturalKey`)
- GDPR requirements are implemented for personal data lifecycle (consent, retention, deletion/export)

## Module Coupling Checklist

- no direct business-rule coupling across unrelated modules
- cross-module flows use integration events
- module contracts are explicit and versionable

## Payments and Billing Separation Checklist

- client-to-studio payments are isolated from studio-to-platform billing
- payment domain models are separated by payment context
- webhooks are validated and reconciled with auditable state transitions

## Operations and Observability Checklist

- structured logs include correlation and tenant context
- sensitive values are masked or excluded
- critical business events are auditable
- audit system is implemented with append-only records and controlled access
- background jobs are idempotent where needed

## Definition of SaaS-Ready at This Stage

FlowOS is considered SaaS-ready at pre-init stage when:

- architecture and stack decisions are documented
- tenant and module boundaries are documented
- patterns for data, events, payments, and UI are documented
- known knowledge gaps are tracked with ownership
