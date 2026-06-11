# Security Baseline

Trace ID: TRC-SEC-BASELINE-001

## Purpose

Define minimum security requirements for FlowOS across application, infrastructure, and data handling layers.

## Core Requirements

- apply least-privilege access for users, services, and integrations
- keep secrets outside source code and rotate them periodically
- enforce HTTPS/TLS everywhere in non-local environments
- keep tenant boundaries enforced in access and data queries

## Authentication and Authorization

- use ASP.NET Core Identity + OpenIddict
- separate platform roles from studio roles
- protect admin and support operations with stronger controls
- require explicit elevation path for cross-tenant operations

## Data Protection and Privacy

- follow GDPR principles: lawful processing, minimization, retention controls
- mask or avoid sensitive data in logs and telemetry
- support delete/export workflows for personal data where required

## Integrations and Webhooks

- validate webhook signatures before state changes
- scope integration credentials per tenant where applicable
- apply rate limiting/WAF protections for public callback endpoints

## Audit and Incident Readiness

- critical business and security actions must be auditable
- audit records must be append-only and access-controlled
- keep trace/correlation identifiers for incident investigation

